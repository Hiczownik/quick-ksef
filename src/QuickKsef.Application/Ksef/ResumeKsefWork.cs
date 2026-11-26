using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Ksef;

/// <summary>
/// Re-queues KSeF work that was interrupted, from the invoices' states in the database. Needed when the job
/// queue lives in memory (production on a serverless database): a restart loses the queue, not the states.
/// </summary>
/// <remarks>
/// An invoice that was "Sending" when the app stopped is sent again. If KSeF had already received it, the second
/// copy comes back as a duplicate (440) and the invoice is marked rejected: a known, rare limitation
/// (docs/decisions.md), better than an invoice stuck in "Sending" forever.
/// </remarks>
public sealed class ResumeKsefWorkHandler(IApplicationDbContext db, IBackgroundJobs jobs)
{
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var waiting = await db.Invoices.AsNoTracking()
            .Where(i => i.KsefStatus == KsefStatus.Sending
                || i.KsefStatus == KsefStatus.Sent
                || (i.KsefStatus == KsefStatus.Accepted && !db.KsefUpos.Any(u => u.InvoiceId == i.Id)))
            .Select(i => new { i.Id, i.KsefStatus })
            .ToListAsync(cancellationToken);

        foreach (var invoice in waiting)
        {
            if (invoice.KsefStatus == KsefStatus.Sending)
            {
                jobs.SendInvoiceToKsef(invoice.Id);
            }
            else if (invoice.KsefStatus == KsefStatus.Sent)
            {
                jobs.CheckKsefStatus(invoice.Id, attempt: 1, KsefJobSupport.FirstStatusCheckDelay);
            }
            else
            {
                jobs.DownloadKsefUpo(invoice.Id);
            }
        }

        return waiting.Count;
    }
}
