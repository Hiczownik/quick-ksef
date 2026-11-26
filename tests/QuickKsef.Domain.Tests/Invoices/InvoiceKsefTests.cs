using QuickKsef.Domain.Common;
using QuickKsef.Domain.Companies;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Domain.Tests.Invoices;

public class InvoiceKsefTests
{
    private static readonly DateOnly Today = new(2026, 11, 26);
    private static readonly KsefNumber Number = KsefNumber.Create("5265877635-20250826-0100001AF629-AF").Value;

    private static Invoice Draft()
    {
        var party = new InvoiceParty("Kowalski IT", Nip.Create("5260250274").Value, Address.Create("ul. Prosta 1", "00-850", "Warszawa").Value);
        var content = InvoiceContent.Create(
            party, null, party, Today, Today, PaymentMethod.Cash, null,
            [new InvoiceLineInput("A", 1m, "szt.", 1m, "23")], new ValidationErrors()).Value;
        return Invoice.CreateDraft(Guid.NewGuid(), content, DateTimeOffset.UtcNow);
    }

    private static Invoice Issued()
    {
        var invoice = Draft();
        invoice.Issue(Today, 1);
        return invoice;
    }

    [Fact]
    public void Draft_cannot_be_sent()
    {
        Assert.Equal(InvoiceErrors.NotIssued, Draft().QueueForKsef().Error);
    }

    [Fact]
    public void Happy_path_ends_accepted_with_a_ksef_number()
    {
        var invoice = Issued();

        Assert.True(invoice.QueueForKsef().IsSuccess);
        invoice.MarkSentToKsef("session-1", "invoice-1");
        invoice.MarkAcceptedByKsef(Number, DateTimeOffset.UtcNow);

        Assert.Equal(KsefStatus.Accepted, invoice.KsefStatus);
        Assert.Equal(Number, invoice.KsefNumber);
        Assert.Equal("invoice-1", invoice.KsefInvoiceReference);
    }

    [Fact]
    public void Cannot_be_queued_twice()
    {
        var invoice = Issued();
        invoice.QueueForKsef();

        Assert.Equal(KsefErrors.AlreadySent, invoice.QueueForKsef().Error);
    }

    [Fact]
    public void Can_be_sent_again_after_ksef_could_not_be_reached()
    {
        var invoice = Issued();
        invoice.QueueForKsef();
        invoice.MarkKsefSendFailed("KSeF could not be reached.");

        var again = invoice.QueueForKsef();

        Assert.True(again.IsSuccess);
        Assert.Equal(KsefStatus.Sending, invoice.KsefStatus);
        Assert.Null(invoice.KsefError);
    }

    [Fact]
    public void Rejected_invoice_cannot_be_sent_again()
    {
        var invoice = Issued();
        invoice.QueueForKsef();
        invoice.MarkSentToKsef("session-1", "invoice-1");
        invoice.MarkRejectedByKsef("440 Duplikat faktury");

        Assert.Equal(KsefErrors.AlreadySent, invoice.QueueForKsef().Error);
        Assert.Equal("440 Duplikat faktury", invoice.KsefError);
    }

    [Fact]
    public void Transitions_out_of_order_are_bugs()
    {
        var invoice = Issued();

        Assert.Throws<InvalidOperationException>(() => invoice.MarkAcceptedByKsef(Number, DateTimeOffset.UtcNow));
        Assert.Throws<InvalidOperationException>(() => invoice.MarkSentToKsef("s", "i"));
    }

    [Fact]
    public void Changing_the_company_nip_disconnects_ksef()
    {
        var details = CompanyDetails.Create("Kowalski IT", "5260250274", "ul. Prosta 1", "00-850", "Warszawa", null).Value;
        var company = Company.Create(Guid.NewGuid(), details);
        company.ConnectToKsef("protected-token", DateTimeOffset.UtcNow);

        company.Update(CompanyDetails.Create("Kowalski IT S.A.", "5260250274", "ul. Prosta 1", "00-850", "Warszawa", null).Value);
        Assert.True(company.IsConnectedToKsef);

        company.Update(CompanyDetails.Create("Kowalski IT S.A.", "7740001454", "ul. Prosta 1", "00-850", "Warszawa", null).Value);
        Assert.False(company.IsConnectedToKsef);
    }
}
