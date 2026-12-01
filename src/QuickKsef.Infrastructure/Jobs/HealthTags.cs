namespace QuickKsef.Infrastructure.Jobs;

/// <summary>Health check tags: "ready" checks need the database, the plain liveness check doesn't.</summary>
public static class HealthTags
{
    public const string Ready = "ready";
}
