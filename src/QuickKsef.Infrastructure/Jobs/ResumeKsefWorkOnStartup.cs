using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using QuickKsef.Application.Ksef;

namespace QuickKsef.Infrastructure.Jobs;

/// <summary>
/// With the in-memory job queue, re-queues interrupted KSeF work once the app has started.
/// </summary>
/// <remarks>
/// It waits for ApplicationStarted on purpose. Run during startup, its first database query held up the host:
/// Kestrel started listening only after the query's retries gave up (100 s in a test with an unreachable
/// database). With a paused serverless database that wakes up in about a minute, the container's health check
/// would fail and the deploy would roll back.
/// </remarks>
internal sealed partial class ResumeKsefWorkOnStartup(
    IServiceScopeFactory scopes,
    IHostApplicationLifetime lifetime,
    ILogger<ResumeKsefWorkOnStartup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (lifetime.ApplicationStarted.Register(() => started.TrySetResult()))
        {
            await started.Task.WaitAsync(stoppingToken);
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var resumed = await scope.ServiceProvider.GetRequiredService<ResumeKsefWorkHandler>().HandleAsync(stoppingToken);
            LogResumed(resumed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Not fatal: the app works; those invoices wait until the next start or until the user sends again.
            LogFailed(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Re-queued KSeF work for {Count} invoices")]
    private partial void LogResumed(int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not re-queue interrupted KSeF work")]
    private partial void LogFailed(Exception exception);
}
