using System.Globalization;
using QuickKsef.Application.Demo;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Tests.Demo;

public class DemoDataTests
{
    private static readonly DateOnly Today = new(2026, 11, 27);
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    private static DemoAccountData Create(int seed = 1) => DemoData.Create(Guid.NewGuid(), Today, Now, new Random(seed));

    [Fact]
    public void Has_a_year_of_issued_invoices_one_correction_and_one_draft()
    {
        var invoices = Create().Invoices;

        Assert.Single(invoices, i => i.Status == InvoiceStatus.Draft);
        var correction = Assert.Single(invoices, i => i.IsCorrection);
        Assert.True(correction.GrossTotal < 0); // a discount
        Assert.All(invoices.Where(i => i.Status == InvoiceStatus.Issued), i =>
            Assert.InRange(i.IssueDate!.Value, Today.AddMonths(-12), Today));
    }

    [Fact]
    public void Numbers_have_no_gaps_in_each_month_and_series()
    {
        var numbers = Create().Invoices
            .Where(i => i.Status == InvoiceStatus.Issued)
            .GroupBy(i => (i.IssueDate!.Value.Year, i.IssueDate.Value.Month, i.Kind));

        Assert.All(numbers, month =>
            Assert.Equal(Enumerable.Range(1, month.Count()), month.Select(i => i.SequenceNumber!.Value).Order()));
    }

    [Fact]
    public void Some_invoices_are_paid_some_unpaid_and_some_overdue()
    {
        var invoices = Create().Invoices.Where(i => i.Status == InvoiceStatus.Issued && !i.IsCorrection).ToList();

        Assert.Contains(invoices, i => i.PaidOn is not null);
        Assert.Contains(invoices, i => i.IsOverdue(Today));
        Assert.Contains(invoices, i => i.PaidOn is null && !i.IsOverdue(Today));
    }

    [Fact]
    public void Every_party_has_a_valid_and_distinct_nip()
    {
        var data = Create();
        var nips = data.Contractors.Select(c => c.Nip.Value).Append(data.Company.Nip.Value).ToList();

        Assert.Equal(nips.Count, nips.Distinct().Count());
        Assert.All(nips, nip => Assert.True(Nip.Create(nip).IsSuccess, nip));
    }

    [Fact]
    public void Random_nips_are_valid_and_differ_between_demo_accounts()
    {
        var random = new Random(42);

        var nips = Enumerable.Range(0, 200).Select(_ => DemoData.RandomNip(random)).ToList();

        Assert.All(nips, nip => Assert.True(Nip.Create(nip).IsSuccess, nip));
        Assert.True(nips.Distinct().Count() > 190, "random NIPs repeat too often");
    }

    [Theory]
    [InlineData("2026-01-31")] // a month with 31 days; a month back has 31 days too
    [InlineData("2026-03-01")] // first day of the month
    [InlineData("2028-02-29")] // leap day
    public void Works_on_any_day_of_the_year(string today)
    {
        var day = DateOnly.Parse(today, CultureInfo.InvariantCulture);

        var data = DemoData.Create(Guid.NewGuid(), day, Now, new Random(1));

        Assert.NotEmpty(data.Invoices);
    }
}
