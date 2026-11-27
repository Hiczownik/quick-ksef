using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

/// <summary>PUT /api/invoices/{id}/correction: what a correction draft can change.</summary>
/// <param name="Lines">The lines after the correction; none at all cancels the invoice.</param>
public sealed record UpdateCorrectionRequest(
    string? CorrectionReason, string? VatExemptionBasis, IReadOnlyList<InvoiceLineRequest>? Lines);

/// <summary>Starts a correction of an issued invoice, as a draft that changes nothing yet.</summary>
public sealed class CreateCorrectionHandler(
    IApplicationDbContext db, ICurrentUser currentUser, TimeProvider timeProvider, GetInvoiceHandler getInvoice)
{
    public async Task<Result<InvoiceDto>> HandleAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        var original = await db.Invoices.AsNoTracking()
            .SingleOrDefaultAsync(i => i.Id == invoiceId && i.OwnerId == currentUser.Id, cancellationToken);
        if (original is null)
        {
            return InvoiceErrors.NotFound;
        }

        var currentLines = await Corrections.CurrentLinesAsync(db, original, cancellationToken);
        var correction = Invoice.CreateCorrectionDraft(original, currentLines, timeProvider.GetUtcNow());
        if (!correction.IsSuccess)
        {
            return correction.Error!;
        }

        db.Invoices.Add(correction.Value);
        await db.SaveChangesAsync(cancellationToken);
        return await getInvoice.HandleAsync(correction.Value.Id, cancellationToken);
    }
}

/// <summary>Saves a correction draft: its reason and its lines after.</summary>
public sealed class UpdateCorrectionHandler(IApplicationDbContext db, ICurrentUser currentUser, GetInvoiceHandler getInvoice)
{
    public async Task<Result<InvoiceDto>> HandleAsync(
        Guid id, UpdateCorrectionRequest request, CancellationToken cancellationToken)
    {
        var correction = await db.Invoices
            .SingleOrDefaultAsync(i => i.Id == id && i.OwnerId == currentUser.Id, cancellationToken);
        if (correction is null || !correction.IsCorrection)
        {
            return InvoiceErrors.NotFound;
        }

        var lines = request.Lines?
            .Select(l => new InvoiceLineInput(l.Name, l.Quantity, l.Unit, l.UnitNetPrice, l.VatRate))
            .ToList();
        var updated = correction.UpdateCorrectionDraft(request.CorrectionReason, lines, request.VatExemptionBasis);
        if (!updated.IsSuccess)
        {
            return updated.Error!;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return InvoiceErrors.ChangedByAnotherRequest;
        }

        return await getInvoice.HandleAsync(id, cancellationToken);
    }
}

internal static class Corrections
{
    /// <summary>
    /// An invoice's lines as they are now: the after-lines of its latest issued correction, or its own lines.
    /// Each correction starts from the previous one, so corrections can follow one another.
    /// </summary>
    public static async Task<IReadOnlyList<InvoiceLine>> CurrentLinesAsync(
        IApplicationDbContext db, Invoice original, CancellationToken cancellationToken)
    {
        var latest = await db.Invoices.AsNoTracking()
            .Where(i => i.CorrectedInvoiceId == original.Id && i.Status == InvoiceStatus.Issued)
            .OrderByDescending(i => i.IssueDate)
            .ThenByDescending(i => i.SequenceNumber)
            .FirstOrDefaultAsync(cancellationToken);
        return latest?.Lines ?? original.Lines;
    }
}
