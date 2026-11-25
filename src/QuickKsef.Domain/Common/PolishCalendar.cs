namespace QuickKsef.Domain.Common;

/// <summary>
/// Invoices and tax registers work on Polish calendar days, not on the server's UTC day:
/// 23:30 UTC in winter is already the next day in Poland.
/// </summary>
public static class PolishCalendar
{
    private static readonly TimeZoneInfo PolandTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    public static DateOnly Today(TimeProvider timeProvider) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), PolandTimeZone).DateTime);
}
