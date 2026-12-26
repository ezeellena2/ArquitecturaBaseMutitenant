using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// Las rutas de los avisos con fecha y del borrado de archivos del Asistente entran y salen sin tocar las demás ni lo que ya espera. Un aviso
/// de bajas va siempre sin organización. Los otros, a nombre de quien los manda.
/// </summary>
public sealed class ScheduledNoticeRouteMigrationTests
{
    private const string Accounts = "identity.process-account-deletion";
    private const string PreviousPlatform = "whatsapp.recheck-waiting-notices";
    private const string PreviousOrganization = "whatsapp.check-waiting-notices";

    private static readonly (string Family, string Contract)[] Own =
    [
        ("work", "invitations.check-expiries"),
        ("work", "integrations.check-credential-expiries"),
        ("files", "assistant.delete-released-files"),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_routes_come_and_go_with_notices_pending()
    {
        await using var isolated = ApiFactory.WithOwnServer();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_ScheduledNoticeRoutes", StringComparison.Ordinal));
        Assert.True(index > 0);
        await using var admin = NpgsqlDataSource.Create(isolated.AdminConnectionString);
        await using (var activate = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local') ON CONFLICT DO NOTHING;
            UPDATE dispatch.routes SET generation = generation + 1, rabbit = true, origin = 'local' WHERE family IN ('work', 'files')
            """)) await activate.ExecuteNonQueryAsync(Ct);

        await migrator.MigrateAsync(migrations[index], Ct);
        await AssertNewRoutesAsync();
        await AssertPreviousRoutesAsync();
        var waiting = await WaitingAsync();
        Assert.Equal(5L, waiting);

        await migrator.MigrateAsync(migrations[index - 1], Ct);
        await AssertUnknownAsync("work", Accounts, caller: null, scope: null);
        foreach (var (family, contract) in Own)
        {
            var organizationId = Guid.NewGuid();
            await AssertUnknownAsync(family, contract, organizationId, organizationId);
        }

        await AssertPreviousRoutesAsync();
        Assert.Equal(waiting, await WaitingAsync());

        await migrator.MigrateAsync(migrations[index], Ct);
        await AssertNewRoutesAsync();

        async Task AssertNewRoutesAsync()
        {
            var organizationId = Guid.NewGuid();
            Assert.True(await SendAsync("work", Accounts, caller: null, scope: null));
            Assert.True(await SendAsync("work", Accounts, organizationId, scope: null));
            await AssertForeignAsync("work", Accounts, organizationId, organizationId);
            foreach (var (family, contract) in Own)
            {
                Assert.True(await SendAsync(family, contract, organizationId, organizationId));
                await AssertForeignAsync(family, contract, organizationId, Guid.NewGuid());
                await AssertUnknownAsync(family == "work" ? "files" : "work", contract, organizationId, organizationId);
            }
        }

        async Task AssertPreviousRoutesAsync()
        {
            var organizationId = Guid.NewGuid();
            Assert.True(await SendAsync("work", PreviousPlatform, organizationId, scope: null));
            await AssertForeignAsync("work", PreviousPlatform, organizationId, organizationId);
            Assert.True(await SendAsync("work", PreviousOrganization, organizationId, organizationId));
            await AssertForeignAsync("work", PreviousOrganization, organizationId, Guid.NewGuid());
        }

        async Task AssertUnknownAsync(string family, string contract, Guid? caller, Guid? scope) => Assert.Contains("Invalid queue contract",
            (await Assert.ThrowsAsync<PostgresException>(() => SendAsync(family, contract, caller, scope))).MessageText, StringComparison.Ordinal);

        async Task AssertForeignAsync(string family, string contract, Guid? caller, Guid? scope) => Assert.Contains("Invalid dispatch scope",
            (await Assert.ThrowsAsync<PostgresException>(() => SendAsync(family, contract, caller, scope))).MessageText, StringComparison.Ordinal);

        async Task<long> WaitingAsync()
        {
            await using var pending = admin.CreateCommand("SELECT count(*) FROM dispatch.dispatch_events WHERE contract = ANY($1) AND published_at IS NULL");
            pending.Parameters.AddWithValue(new[] { Accounts }.Concat(Own.Select(route => route.Contract)).ToArray());
            return Assert.IsType<long>(await pending.ExecuteScalarAsync(Ct));
        }

        async Task<bool> SendAsync(string family, string contract, Guid? caller, Guid? scope)
        {
            await using var session = new NpgsqlConnection(isolated.RuntimeConnectionString);
            await session.OpenAsync(Ct);
            await using var tx = await session.BeginTransactionAsync(Ct);
            await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", session, tx);
            enter.Parameters.AddWithValue(caller?.ToString() ?? string.Empty);
            await enter.ExecuteNonQueryAsync(Ct);
            await using var send = new NpgsqlCommand("""
                SELECT messaging.route_message($1, $2, $3, convert_to(jsonb_build_object('TenantId', $3)::text, 'UTF8'), interval '0')
                """, session, tx);
            send.Parameters.AddWithValue(family);
            send.Parameters.AddWithValue(contract);
            send.Parameters.Add(new NpgsqlParameter { Value = (object?)scope ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Uuid });
            var routed = Assert.IsType<bool>(await send.ExecuteScalarAsync(Ct));
            await tx.CommitAsync(Ct);
            return routed;
        }
    }
}
