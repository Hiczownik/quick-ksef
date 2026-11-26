namespace QuickKsef.Infrastructure.Jobs;

/// <summary>Where Hangfire keeps its queue (BackgroundJobs:Storage).</summary>
public enum JobStorageKind
{
    /// <summary>In the app's SQL Server database: jobs survive restarts. Development and tests.</summary>
    SqlServer,

    /// <summary>In memory, so a serverless database can pause; work is re-queued from invoice states at startup.</summary>
    InMemory,
}

/// <summary>Health check tags: "ready" checks need the database, the plain liveness check doesn't.</summary>
public static class HealthTags
{
    public const string Ready = "ready";
}
