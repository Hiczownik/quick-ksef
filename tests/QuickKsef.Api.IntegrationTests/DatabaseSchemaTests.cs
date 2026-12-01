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

    [Fact]
    public async Task Times_with_an_offset_are_stored_as_the_same_instant_in_utc()
    {
        // KSeF answers in Polish time (+01:00); Npgsql refuses any offset but UTC unless the model converts it.
        var polishTime = new DateTimeOffset(2026, 12, 1, 10, 30, 0, TimeSpan.FromHours(1));
        var userId = await factory.CreateUserAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<QuickKsefDbContext>();
            await db.Users.Where(u => u.Id == userId)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.LockoutEnd, polishTime));
            var user = await db.Users.SingleAsync(u => u.Id == userId);
            user.DemoExpiresAt = polishTime;
            await db.SaveChangesAsync();
        }

        using var check = factory.Services.CreateScope();
        var stored = await check.ServiceProvider.GetRequiredService<QuickKsefDbContext>().Users.SingleAsync(u => u.Id == userId);
        Assert.Equal(polishTime, stored.DemoExpiresAt);         // the same instant
        Assert.Equal(TimeSpan.Zero, stored.DemoExpiresAt!.Value.Offset);
    }
}
