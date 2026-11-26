using Microsoft.Extensions.DependencyInjection;

namespace QuickKsef.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers every use case handler ("...Handler") and background job ("...Job") in this assembly,
    /// so a new feature doesn't need a manual registration line.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var handlers = typeof(DependencyInjection).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && (t.Name.EndsWith("Handler", StringComparison.Ordinal) || t.Name.EndsWith("Job", StringComparison.Ordinal)));

        foreach (var handler in handlers)
        {
            services.AddScoped(handler);
        }

        return services;
    }
}
