using Microsoft.Extensions.DependencyInjection;
using QuickKsef.Application.Common;
using QuickKsef.Application.Ksef;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;
using QuickKsef.Infrastructure.Persistence;

namespace QuickKsef.Api.IntegrationTests.Ksef;

/// <summary>
/// With the in-memory job queue (production), a restart loses queued jobs; the invoices' KSeF states in the
/// database say what to re-queue. Runs against the real test database with a recording job queue.
/// </summary>
[Collection(ApiTestGroup.Name)]
public class ResumeKsefWorkTests(QuickKsefApiFactory factory)
{
    private static readonly DateOnly Today = new(2026, 11, 26);
    private static readonly KsefNumber Number = KsefNumber.Create("5265877635-20250826-0100001AF629-AF").Value;

    private sealed class RecordingJobs : IBackgroundJobs
    {
        public List<string> Calls { get; } = [];

        public void SendInvoiceToKsef(Guid invoiceId) => Calls.Add($"send {invoiceId}");

        public void CheckKsefStatus(Guid invoiceId, int attempt, TimeSpan delay) => Calls.Add($"check {invoiceId}");

        public void DownloadKsefUpo(Guid invoiceId) => Calls.Add($"upo {invoiceId}");
    }

    private static Invoice Issued(Guid ownerId, int sequence)
    {
        var party = new InvoiceParty("Kowalski IT", Nip.Create("5260250274").Value, Address.Create("ul. Prosta 1", "00-850", "Warszawa").Value);
        var content = InvoiceContent.Create(
            party, null, party, Today, Today, PaymentMethod.Cash, null,
            [new InvoiceLineInput("A", 1m, "szt.", 1m, "23")], new ValidationErrors()).Value;
        var invoice = Invoice.CreateDraft(ownerId, content, DateTimeOffset.UtcNow);
        invoice.Issue(Today, sequence);
        return invoice;
    }

    [Fact]
    public async Task Re_queues_exactly_the_interrupted_work()
    {
        var owner = await factory.CreateUserAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuickKsefDbContext>();

        var notSent = Issued(owner, 1);
        var sending = Issued(owner, 2);
        sending.QueueForKsef();
        var sent = Issued(owner, 3);
        sent.QueueForKsef();
        sent.MarkSentToKsef("session", "invoice");
        var acceptedWithoutUpo = Issued(owner, 4);
        acceptedWithoutUpo.QueueForKsef();
        acceptedWithoutUpo.MarkSentToKsef("session", "invoice");
        acceptedWithoutUpo.MarkAcceptedByKsef(Number, DateTimeOffset.UtcNow);
        var done = Issued(owner, 5);
        done.QueueForKsef();
        done.MarkSentToKsef("session", "invoice");
        done.MarkAcceptedByKsef(Number, DateTimeOffset.UtcNow);
        db.Invoices.AddRange(notSent, sending, sent, acceptedWithoutUpo, done);
        db.KsefUpos.Add(KsefUpo.Create(done.Id, [1], DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();

        var jobs = new RecordingJobs();
        await new ResumeKsefWorkHandler(db, jobs).HandleAsync(CancellationToken.None);

        // Only this test's invoices: other tests share the database.
        var mine = new[] { notSent.Id, sending.Id, sent.Id, acceptedWithoutUpo.Id, done.Id };
        Assert.Equivalent(
            new[] { $"send {sending.Id}", $"check {sent.Id}", $"upo {acceptedWithoutUpo.Id}" },
            jobs.Calls.Where(call => mine.Any(id => call.EndsWith(id.ToString(), StringComparison.Ordinal))));
    }
}
