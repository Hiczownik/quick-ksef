using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using QuickKsef.Application.Common;
using QuickKsef.Application.Invoices;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Ksef;

/// <summary>
/// "Send to KSeF": marks the issued invoice as queued and hands the work to a background job,
/// so the request returns at once and sending survives a restart of the app.
/// </summary>
public sealed class QueueInvoiceForKsefHandler(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    IBackgroundJobs jobs)
{
    public async Task<Result<InvoiceDto>> HandleAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices
            .SingleOrDefaultAsync(i => i.Id == invoiceId && i.OwnerId == currentUser.Id, cancellationToken);
        if (invoice is null)
        {
            return InvoiceErrors.NotFound;
        }

        var company = await db.Companies.AsNoTracking()
            .SingleOrDefaultAsync(c => c.OwnerId == currentUser.Id, cancellationToken);
        if (company is not { IsConnectedToKsef: true })
        {
            return KsefErrors.NotConnected;
        }

        var queued = invoice.QueueForKsef();
        if (!queued.IsSuccess)
        {
            return queued.Error!;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Two clicks at the same moment: the other request already queued it.
            return KsefErrors.AlreadySent;
        }

        // Enqueued only after the save: a job never sees an invoice that isn't marked as queued yet.
        jobs.SendInvoiceToKsef(invoiceId);
        return InvoiceDto.From(invoice);
    }
}

internal static class KsefJobSupport
{
    /// <summary>Status checks: quickly at first, then less often; KSeF usually answers within seconds.</summary>
    public const int MaxStatusChecks = 30;
    public static readonly TimeSpan FirstStatusCheckDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxStatusCheckDelay = TimeSpan.FromMinutes(1);

    public static TimeSpan StatusCheckDelay(int attempt) =>
        TimeSpan.FromSeconds(Math.Min(Math.Pow(2, attempt), MaxStatusCheckDelay.TotalSeconds));

    /// <summary>The company's credentials for KSeF, or null when it isn't connected any more.</summary>
    public static async Task<KsefCredentials?> CredentialsAsync(
        IApplicationDbContext db, ISecretProtector protector, Guid ownerId, CancellationToken cancellationToken)
    {
        var company = await db.Companies.AsNoTracking()
            .SingleOrDefaultAsync(c => c.OwnerId == ownerId, cancellationToken);
        return company?.ProtectedKsefToken is { } protectedToken
            ? new KsefCredentials(company.Nip, protector.Unprotect(protectedToken))
            : null;
    }
}

/// <summary>Background job: builds the FA(3) XML and sends it to KSeF.</summary>
public sealed partial class SendInvoiceToKsefJob(
    IApplicationDbContext db,
    IKsefClient ksef,
    IInvoiceXmlWriter xmlWriter,
    ISecretProtector protector,
    IBackgroundJobs jobs,
    TimeProvider timeProvider,
    ILogger<SendInvoiceToKsefJob> logger)
{
    public async Task RunAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);
        // Already handled (or the job runs a second time): nothing to do. Running twice is harmless.
        if (invoice is null || invoice.KsefStatus != KsefStatus.Sending)
        {
            return;
        }

        var credentials = await KsefJobSupport.CredentialsAsync(db, protector, invoice.OwnerId, cancellationToken);
        if (credentials is null)
        {
            invoice.MarkKsefSendFailed("The company is not connected to KSeF any more.");
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var xml = xmlWriter.WriteFa3(invoice, timeProvider.GetUtcNow());
        KsefSubmission submission;
        try
        {
            submission = await ksef.SendInvoiceAsync(credentials, xml, cancellationToken);
        }
        catch (KsefException exception)
        {
            // Not retried automatically: a send that timed out may have arrived, and a second one would be
            // rejected as a duplicate. The user sees the reason and can send again.
            LogSendFailed(invoice.Number, exception);
            invoice.MarkKsefSendFailed(exception.Message);
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        invoice.MarkSentToKsef(submission.SessionReferenceNumber, submission.InvoiceReferenceNumber);
        // The XML can't be written again identically (its header holds the time it was made), and KSeF knows the
        // invoice by this file's hash: the buyer's download and the QR code must use exactly this file.
        db.KsefInvoiceFiles.Add(KsefInvoiceFile.Create(invoice.Id, xml, timeProvider.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        jobs.CheckKsefStatus(invoiceId, attempt: 1, KsefJobSupport.FirstStatusCheckDelay);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sending invoice {Number} to KSeF failed")]
    private partial void LogSendFailed(string? number, Exception exception);
}

/// <summary>Background job: asks KSeF about a sent invoice until it's accepted or rejected.</summary>
public sealed partial class CheckKsefStatusJob(
    IApplicationDbContext db,
    IKsefClient ksef,
    ISecretProtector protector,
    IBackgroundJobs jobs,
    TimeProvider timeProvider,
    ILogger<CheckKsefStatusJob> logger)
{
    /// <remarks>
    /// A <see cref="KsefException"/> is not caught: reading a status is safe to repeat,
    /// so the job scheduler retries it automatically.
    /// </remarks>
    public async Task RunAsync(Guid invoiceId, int attempt, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);
        if (invoice is not { KsefStatus: KsefStatus.Sent })
        {
            return;
        }

        var credentials = await KsefJobSupport.CredentialsAsync(db, protector, invoice.OwnerId, cancellationToken);
        if (credentials is null)
        {
            LogNotConnected(invoice.Number);
            return;
        }

        var status = await ksef.GetInvoiceStatusAsync(
            credentials,
            new KsefSubmission(invoice.KsefSessionReference!, invoice.KsefInvoiceReference!),
            cancellationToken);

        switch (status.State)
        {
            case KsefInvoiceState.Processing when attempt < KsefJobSupport.MaxStatusChecks:
                jobs.CheckKsefStatus(invoiceId, attempt + 1, KsefJobSupport.StatusCheckDelay(attempt));
                return;

            case KsefInvoiceState.Processing:
                LogStillProcessing(invoice.Number, attempt);
                return;

            case KsefInvoiceState.Accepted:
            {
                // A number that fails its checksum would be a KSeF or protocol error: throw, so the check is retried.
                var number = KsefNumber.Create(status.KsefNumber);
                if (!number.IsSuccess)
                {
                    throw new KsefException($"KSeF returned an invalid KSeF number: {status.KsefNumber}");
                }

                invoice.MarkAcceptedByKsef(number.Value, timeProvider.GetUtcNow());
                await db.SaveChangesAsync(cancellationToken);
                jobs.DownloadKsefUpo(invoiceId);
                return;
            }

            case KsefInvoiceState.Rejected:
                var details = status.Details.Count > 0 ? $" ({string.Join("; ", status.Details)})" : string.Empty;
                invoice.MarkRejectedByKsef($"{status.Code} {status.Description}{details}");
                await db.SaveChangesAsync(cancellationToken);
                return;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Invoice {Number} is sent, but its company is not connected to KSeF any more")]
    private partial void LogNotConnected(string? number);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Invoice {Number} is still processed by KSeF after {Attempts} checks")]
    private partial void LogStillProcessing(string? number, int attempts);
}

/// <summary>Background job: downloads and stores the UPO of an accepted invoice. Retried automatically on failure.</summary>
public sealed class DownloadKsefUpoJob(
    IApplicationDbContext db,
    IKsefClient ksef,
    ISecretProtector protector,
    TimeProvider timeProvider)
{
    public async Task RunAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.AsNoTracking().SingleOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);
        if (invoice is not { KsefStatus: KsefStatus.Accepted }
            || await db.KsefUpos.AnyAsync(u => u.InvoiceId == invoiceId, cancellationToken))
        {
            return;
        }

        var credentials = await KsefJobSupport.CredentialsAsync(db, protector, invoice.OwnerId, cancellationToken)
            ?? throw new KsefException("The company is not connected to KSeF, the UPO can't be downloaded.");

        var upo = await ksef.GetUpoAsync(
            credentials,
            new KsefSubmission(invoice.KsefSessionReference!, invoice.KsefInvoiceReference!),
            cancellationToken);

        db.KsefUpos.Add(KsefUpo.Create(invoiceId, upo, timeProvider.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
    }
}
