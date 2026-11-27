using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

/// <param name="PaidOn">When the money arrived. Nullable so a missing date is reported on the field, not as 0001-01-01.</param>
public sealed record MarkInvoicePaidCommand(DateOnly? PaidOn);

/// <summary>Records that the buyer paid an issued invoice, and when.</summary>
public sealed class MarkInvoicePaidHandler(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    GetInvoiceHandler getInvoice)
{
    public async Task<Result<InvoiceDto>> HandleAsync(
        Guid id, MarkInvoicePaidCommand command, CancellationToken cancellationToken)
    {
        if (command.PaidOn is not { } paidOn)
        {
            return InvoiceErrors.PaymentDateMissing;
        }

        return await InvoicePaymentSupport.ChangeAsync(
            db, currentUser, getInvoice, id,
            invoice => invoice.MarkAsPaid(paidOn, PolishCalendar.Today(timeProvider)),
            cancellationToken);
    }
}

/// <summary>Takes back a payment recorded by mistake.</summary>
public sealed class MarkInvoiceUnpaidHandler(IApplicationDbContext db, ICurrentUser currentUser, GetInvoiceHandler getInvoice)
{
    public Task<Result<InvoiceDto>> HandleAsync(Guid id, CancellationToken cancellationToken) =>
        InvoicePaymentSupport.ChangeAsync(db, currentUser, getInvoice, id, invoice => invoice.MarkAsUnpaid(), cancellationToken);
}

internal static class InvoicePaymentSupport
{
    /// <summary>Loads the user's invoice, applies the change, saves it and returns the whole invoice again.</summary>
    /// <remarks>
    /// The answer comes from <see cref="GetInvoiceHandler"/>, so it carries everything the invoice page shows (the UPO,
    /// the KSeF verification link), not only what's on the invoice row.
    /// </remarks>
    public static async Task<Result<InvoiceDto>> ChangeAsync(
        IApplicationDbContext db,
        ICurrentUser currentUser,
        GetInvoiceHandler getInvoice,
        Guid id,
        Func<Invoice, Result> change,
        CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices
            .SingleOrDefaultAsync(i => i.Id == id && i.OwnerId == currentUser.Id, cancellationToken);
        if (invoice is null)
        {
            return InvoiceErrors.NotFound;
        }

        var changed = change(invoice);
        if (!changed.IsSuccess)
        {
            return changed.Error!;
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
