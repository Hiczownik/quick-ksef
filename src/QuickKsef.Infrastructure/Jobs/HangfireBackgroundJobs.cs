using Hangfire;
using QuickKsef.Application.Common;
using QuickKsef.Application.Ksef;

namespace QuickKsef.Infrastructure.Jobs;

/// <summary>
/// Hangfire stores each job in SQL Server and runs it in the background, so it survives a restart.
/// CancellationToken.None in the expressions is replaced by Hangfire with the server's shutdown token.
/// </summary>
internal sealed class HangfireBackgroundJobs(IBackgroundJobClient client) : IBackgroundJobs
{
    public void SendInvoiceToKsef(Guid invoiceId) =>
        client.Enqueue<SendInvoiceToKsefJob>(job => job.RunAsync(invoiceId, CancellationToken.None));

    public void CheckKsefStatus(Guid invoiceId, int attempt, TimeSpan delay) =>
        client.Schedule<CheckKsefStatusJob>(job => job.RunAsync(invoiceId, attempt, CancellationToken.None), delay);

    public void DownloadKsefUpo(Guid invoiceId) =>
        client.Enqueue<DownloadKsefUpoJob>(job => job.RunAsync(invoiceId, CancellationToken.None));
}

/// <summary>For app instances that don't run jobs (e.g. a test without a database): queueing is refused loudly.</summary>
internal sealed class DisabledBackgroundJobs : IBackgroundJobs
{
    private const string Message = "Background jobs are disabled (BackgroundJobs:Enabled = false).";

    public void SendInvoiceToKsef(Guid invoiceId) => throw new InvalidOperationException(Message);

    public void CheckKsefStatus(Guid invoiceId, int attempt, TimeSpan delay) => throw new InvalidOperationException(Message);

    public void DownloadKsefUpo(Guid invoiceId) => throw new InvalidOperationException(Message);
}
