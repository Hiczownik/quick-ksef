using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

/// <summary>
/// Issues a draft: gives it the next number of the month and freezes it.
/// </summary>
/// <remarks>
/// Numbers must be sequential without gaps. The next number is "highest number this month + 1",
/// so a number exists only once an invoice with it is saved: no counter can run ahead and leave a gap.
/// Two requests issuing at the same moment would pick the same number; the unique index on the number
/// rejects the second one, which then tries again with the next number. A rowversion on the invoice
/// stops the same draft from being issued twice in parallel.
/// </remarks>
/// <remarks>
/// A foreign-currency invoice gets its NBP rate here (art. 31a of the VAT act), fetched once and kept for retries.
/// </remarks>
public sealed class IssueInvoiceHandler(
    IApplicationDbContext db, ICurrentUser currentUser, TimeProvider timeProvider, IExchangeRates exchangeRates)
{
    private const int MaxAttempts = 10;

    public async Task<Result<InvoiceDto>> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        ExchangeRate? rate = null;
        for (var attempt = 1; ; attempt++)
        {
            var invoice = await db.Invoices
                .SingleOrDefaultAsync(i => i.Id == id && i.OwnerId == currentUser.Id, cancellationToken);
            if (invoice is null)
            {
                return InvoiceErrors.NotFound;
            }

            var today = PolishCalendar.Today(timeProvider);
            var monthStart = new DateOnly(today.Year, today.Month, 1);
            var nextMonthStart = monthStart.AddMonths(1);

            var lastNumber = await db.Invoices
                .Where(i => i.OwnerId == currentUser.Id
                    && i.Status == InvoiceStatus.Issued
                    && i.Kind == invoice.Kind
                    && i.IssueDate >= monthStart
                    && i.IssueDate < nextMonthStart)
                .MaxAsync(i => i.SequenceNumber, cancellationToken) ?? 0;

            if (invoice.IsInForeignCurrency && rate is null)
            {
                var fetched = await exchangeRates.LastBeforeAsync(
                    invoice.Currency, invoice.ExchangeRateDay(today), cancellationToken);
                if (!fetched.IsSuccess)
                {
                    return fetched.Error!;
                }

                rate = fetched.Value;
            }

            Result issued;
            if (invoice.IsCorrection)
            {
                var original = await db.Invoices.AsNoTracking()
                    .SingleAsync(i => i.Id == invoice.CorrectedInvoiceId, cancellationToken);
                if (!invoice.StartsFrom(await Corrections.CurrentLinesAsync(db, original, cancellationToken)))
                {
                    return InvoiceErrors.CorrectionOutdated;
                }

                issued = invoice.IssueCorrection(today, lastNumber + 1, original);
            }
            else
            {
                issued = invoice.Issue(today, lastNumber + 1, rate);
            }

            if (!issued.IsSuccess)
            {
                return issued.Error!;
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return InvoiceDto.From(invoice);
            }
            catch (Exception exception) when (
                exception is UniqueConstraintViolationException or DbUpdateConcurrencyException && attempt < MaxAttempts)
            {
                // Someone else took this number or changed this invoice. Start again from fresh data.
                db.ChangeTracker.Clear();
            }
        }
    }
}
