using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppBroadcastTests
{
    [Fact]
    public async Task Broadcast_windows_allow_an_empty_rollback_and_protect_existing_schedules()
    {
        await using var isolated = ApiFactory.WithOwnServer();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppBroadcastWindows", StringComparison.Ordinal));
        Assert.True(index > 0);
        await migrator.MigrateAsync(migrations[index - 1], Ct);
        await migrator.MigrateAsync(migrations[index], Ct);
        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.False(db.Database.HasPendingModelChanges());

        await using var host = WhatsAppAttentionJourney.Host(isolated, new FakeGraph(), templates: new FakeTemplates());
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, owner, Ct);
        var id = await StageDueBroadcastAsync(host, owner, anonymous, "Promo persistida", "promo_persistida",
            WhatsAppAttentionJourney.NewPhone());
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1], Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains("Broadcast windows", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(1, (await DetailAsync(owner, id)).GetProperty("broadcast").GetProperty("scheduleRevision").GetInt32());
    }
}
