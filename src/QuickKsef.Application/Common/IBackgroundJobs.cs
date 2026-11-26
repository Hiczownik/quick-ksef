namespace QuickKsef.Application.Common;

/// <summary>
/// Work that runs outside the HTTP request: talking to KSeF can take seconds and must survive restarts.
/// Implemented with Hangfire (jobs stored in SQL Server, retried after failures).
/// </summary>
public interface IBackgroundJobs
{
    void SendInvoiceToKsef(Guid invoiceId);

    void CheckKsefStatus(Guid invoiceId, int attempt, TimeSpan delay);

    void DownloadKsefUpo(Guid invoiceId);
}
