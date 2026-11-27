using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Domain.Tests.Invoices;

public class InvoicePaymentTests
{
    private static readonly DateOnly IssueDay = new(2026, 11, 10);
    private static readonly DateOnly DueDay = new(2026, 11, 24);

    private static Invoice Draft()
    {
        var party = new InvoiceParty("Kowalski IT", Nip.Create("5260250274").Value, Address.Create("ul. Prosta 1", "00-850", "Warszawa").Value);
        var content = InvoiceContent.Create(
            party, null, party, IssueDay, DueDay, PaymentMethod.Cash, null,
            [new InvoiceLineInput("A", 1m, "szt.", 1m, "23")], new ValidationErrors()).Value;
        return Invoice.CreateDraft(Guid.NewGuid(), content, DateTimeOffset.UtcNow);
    }

    private static Invoice Issued()
    {
        var invoice = Draft();
        invoice.Issue(IssueDay, 1);
        return invoice;
    }

    [Fact]
    public void Issued_invoice_is_unpaid_until_marked_paid()
    {
        var invoice = Issued();

        Assert.Null(invoice.PaidOn);
        Assert.True(invoice.MarkAsPaid(IssueDay.AddDays(3), today: DueDay).IsSuccess);
        Assert.Equal(IssueDay.AddDays(3), invoice.PaidOn);
    }

    [Fact]
    public void Payment_can_be_taken_back()
    {
        var invoice = Issued();
        invoice.MarkAsPaid(IssueDay, today: IssueDay);

        Assert.True(invoice.MarkAsUnpaid().IsSuccess);
        Assert.Null(invoice.PaidOn);
    }

    [Fact]
    public void Payment_date_cannot_be_in_the_future()
    {
        var invoice = Issued();

        var result = invoice.MarkAsPaid(DueDay.AddDays(1), today: DueDay);

        Assert.Equal(InvoiceErrors.PaidInFuture, result.Error);
        Assert.Null(invoice.PaidOn);
    }

    [Fact]
    public void Payment_before_the_issue_date_is_fine()
    {
        // Paid in advance, or in cash when the goods were picked up.
        Assert.True(Issued().MarkAsPaid(IssueDay.AddDays(-5), today: IssueDay).IsSuccess);
    }

    [Fact]
    public void Draft_cannot_be_paid_or_unpaid()
    {
        Assert.Equal(InvoiceErrors.DraftCannotBePaid, Draft().MarkAsPaid(IssueDay, IssueDay).Error);
        Assert.Equal(InvoiceErrors.DraftCannotBePaid, Draft().MarkAsUnpaid().Error);
    }

    [Theory]
    [InlineData("2026-11-24", false)] // the due day itself: still on time
    [InlineData("2026-11-25", true)]  // the day after
    public void Unpaid_invoice_is_overdue_after_its_due_date(string today, bool overdue)
    {
        Assert.Equal(overdue, Issued().IsOverdue(DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Paid_invoice_and_draft_are_never_overdue()
    {
        var paid = Issued();
        paid.MarkAsPaid(IssueDay, IssueDay);
        var muchLater = DueDay.AddYears(1);

        Assert.False(paid.IsOverdue(muchLater));
        Assert.False(Draft().IsOverdue(muchLater));
    }
}
