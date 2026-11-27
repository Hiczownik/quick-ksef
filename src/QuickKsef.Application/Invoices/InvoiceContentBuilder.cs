using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

/// <summary>
/// Turns the form data into validated invoice content: copies the seller from the company profile
/// and the buyer from the chosen contractor. Shared by "create draft" and "update draft".
/// </summary>
internal static class InvoiceContentBuilder
{
    public static readonly Error CompanyMissing = new(
        "Invoice.CompanyMissing", "Set up your company profile before creating invoices.", ErrorType.Validation);

    public static async Task<Result<InvoiceContent>> BuildAsync(
        IApplicationDbContext db, Guid ownerId, SaveInvoiceRequest request, CancellationToken cancellationToken)
    {
        var company = await db.Companies.AsNoTracking().SingleOrDefaultAsync(c => c.OwnerId == ownerId, cancellationToken);
        if (company is null)
        {
            return CompanyMissing;
        }

        var errors = new ValidationErrors();

        InvoiceParty? buyer = null;
        if (request.ContractorId is { } contractorId)
        {
            var contractor = await db.Contractors.AsNoTracking()
                .SingleOrDefaultAsync(c => c.Id == contractorId && c.OwnerId == ownerId, cancellationToken);

            if (contractor is null)
            {
                errors.Add("contractorId", "Contractor not found.");
            }
            else
            {
                buyer = new InvoiceParty(contractor.Name, contractor.Nip, contractor.Address);
            }
        }

        var lines = request.Lines?
            .Select(l => new InvoiceLineInput(l.Name, l.Quantity, l.Unit, l.UnitNetPrice, l.VatRate))
            .ToList();

        return InvoiceContent.Create(
            new InvoiceParty(company.Name, company.Nip, company.Address),
            company.BankAccount,
            buyer,
            request.SaleDate,
            request.DueDate,
            request.PaymentMethod,
            request.VatExemptionBasis,
            lines,
            errors,
            request.Currency);
    }
}
