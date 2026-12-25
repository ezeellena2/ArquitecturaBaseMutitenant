using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// La ruta de la señal de los avisos del tope entra y sale sin tocar lo pendiente ni los demás contratos. Lo que espera está en la tabla de
/// los avisos, que la versión anterior recorre por reloj: volver atrás no pide consumir antes las señales (ADR 0060).
/// </summary>
public sealed class AssistantBudgetRecheckRouteMigrationTests
{
    private const string Signal = "assistant.recheck-budget-alerts";
    private const string PreviousPlatform = "identity.notify-account-recovery";
    private const string PreviousOrganization = "whatsapp.check-waiting-notices";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_route_of_the_signal_comes_and_goes_with_notices_and_signals_pending()
    {
        await using var isolated = ApiFactory.WithOwnServer();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_AssistantBudgetRecheckRoute", StringComparison.Ordinal));
        Assert.True(index > 0);
        await using var admin = NpgsqlDataSource.Create(isolated.AdminConnectionString);
        await using (var activate = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local') ON CONFLICT DO NOTHING;
            UPDATE dispatch.routes SET generation = generation + 1, rabbit = true, origin = 'local' WHERE family = 'work'
            """)) await activate.ExecuteNonQueryAsync(Ct);
        var startUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var month = AssistantBudgetMonth.Create(Guid.NewGuid(), DateOnly.FromDateTime(startUtc), "UTC", startUtc, startUtc.AddMonths(1));
        var alert = AssistantBudgetAlert.Create(month.OrganizationId, month.Id, AssistantKeyFunding.OwnKey, 80,
            AssistantBudgetWorld.Usd(80), AssistantBudgetWorld.Usd(100));
        db.AddRange(month, alert);
        await db.SaveChangesAsync(Ct);

        await migrator.MigrateAsync(migrations[index], Ct);
        await AssertSignalAsync(accepted: true);
        await AssertPreviousContractsAsync();

        await migrator.MigrateAsync(migrations[index - 1], Ct);
        await AssertSignalAsync(accepted: false);
        await AssertPreviousContractsAsync();
        await using (var pending = admin.CreateCommand($"""
            SELECT (SELECT count(*) FROM platform."AssistantBudgetAlerts" WHERE "Id" = '{alert.Id}' AND "EnqueuedAtUtc" IS NULL AND "ExpiredAtUtc" IS NULL)
                 + (SELECT count(*) FROM dispatch.dispatch_events WHERE contract = '{Signal}' AND tenant_id IS NULL AND published_at IS NULL)
            """)) Assert.Equal(3L, await pending.ExecuteScalarAsync(Ct));

        await migrator.MigrateAsync(migrations[index], Ct);
        await AssertSignalAsync(accepted: true);

        // Un cambio la deja sin organización, desde Plataforma o desde adentro de una. A nombre de una organización no entra.
        async Task AssertSignalAsync(bool accepted)
        {
            var organizationId = Guid.NewGuid();
            if (accepted)
            {
                Assert.True(await SendAsync(Signal, caller: null, scope: null));
                Assert.True(await SendAsync(Signal, organizationId, scope: null));
            }
            else
            {
                var unknown = await Assert.ThrowsAsync<PostgresException>(() => SendAsync(Signal, caller: null, scope: null));
                Assert.Contains("Invalid queue contract", unknown.MessageText, StringComparison.Ordinal);
            }

            await Assert.ThrowsAsync<PostgresException>(() => SendAsync(Signal, organizationId, organizationId));
        }

        async Task AssertPreviousContractsAsync()
        {
            var organizationId = Guid.NewGuid();
            Assert.True(await SendAsync(PreviousPlatform, organizationId, scope: null));
            Assert.True(await SendAsync(PreviousOrganization, organizationId, organizationId));
            await Assert.ThrowsAsync<PostgresException>(() => SendAsync(PreviousOrganization, organizationId, Guid.NewGuid()));
        }

        async Task<bool> SendAsync(string contract, Guid? caller, Guid? scope)
        {
            await using var session = new NpgsqlConnection(isolated.RuntimeConnectionString);
            await session.OpenAsync(Ct);
            await using var tx = await session.BeginTransactionAsync(Ct);
            await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", session, tx);
            enter.Parameters.AddWithValue(caller?.ToString() ?? string.Empty);
            await enter.ExecuteNonQueryAsync(Ct);
            await using var send = new NpgsqlCommand("""
                SELECT messaging.route_message('work', $1, $2, convert_to(jsonb_build_object('TenantId', $2)::text, 'UTF8'), interval '0')
                """, session, tx);
            send.Parameters.AddWithValue(contract);
            send.Parameters.Add(new NpgsqlParameter { Value = (object?)scope ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Uuid });
            var routed = Assert.IsType<bool>(await send.ExecuteScalarAsync(Ct));
            await tx.CommitAsync(Ct);
            return routed;
        }
    }
}
