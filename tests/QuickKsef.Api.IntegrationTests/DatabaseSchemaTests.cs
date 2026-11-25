using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickKsef.Infrastructure.Persistence;

namespace QuickKsef.Api.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public class DatabaseSchemaTests(QuickKsefApiFactory factory)
{
    [Fact]
    public async Task All_migrations_are_applied()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuickKsefDbContext>();

        var pending = await db.Database.GetPendingMigrationsAsync();

        Assert.Empty(pending);
    }

    [Fact]
    public void Model_has_no_changes_missing_a_migration()
    {
        // Fails when someone changes an entity but forgets to run "dotnet ef migrations add".
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuickKsefDbContext>();

        Assert.False(db.Database.HasPendingModelChanges());
    }
}
