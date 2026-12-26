using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using NpgsqlTypes;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// El despliegue del trabajo 12 agrega los dos avisos de difusiones, la marca de uno, cómo reemplazarla y la consulta del arranque. La versión anterior sigue
/// mandando los suyos y recorriendo sus difusiones, antes y después de volver atrás.
/// </summary>
public sealed class WhatsAppBroadcastNoticeRouteMigrationTests
{
    private const string Check = "whatsapp.check-broadcasts";
    private const string Recheck = "whatsapp.recheck-broadcasts";
    private const string PreviousTurn = "whatsapp.download-chat-media";
    private const string PreviousOrganization = "whatsapp.check-flow-deprecation";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_notices_come_and_go_and_the_previous_version_keeps_its_own()
    {
        await using var isolated = ApiFactory.WithOwnServer();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var first = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppBroadcastNoticeRoutes", StringComparison.Ordinal));
        var last = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppOpenBroadcastDiscoveryByStatus", StringComparison.Ordinal));
        Assert.True(first > 0 && last > first && migrations[last - 1].EndsWith("_WhatsAppBroadcastPlaceIndexes", StringComparison.Ordinal));
        await using var admin = NpgsqlDataSource.Create(isolated.AdminConnectionString);
        await using (var activate = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local') ON CONFLICT DO NOTHING;
            UPDATE dispatch.routes SET generation = generation + 1, rabbit = true, origin = 'local' WHERE family = 'whatsapp'
            """)) await activate.ExecuteNonQueryAsync(Ct);

        await migrator.MigrateAsync(migrations[last], Ct);
        await AssertNoticesAsync(accepted: true);
        Assert.Equal((1L, 2L), await CountAsync());

        // Volver atrás solo la última deja la búsqueda del arranque como estaba.
        await migrator.MigrateAsync(migrations[last - 1], Ct);
        Assert.Equal((1L, 2L), await CountAsync());
        await using (var search = admin.CreateCommand("SELECT count(*) FROM tenant.list_whatsapp_organizations_with_open_broadcasts(NULL, 100)"))
            Assert.Equal(0L, await search.ExecuteScalarAsync(Ct));

        await migrator.MigrateAsync(migrations[first - 1], Ct);
        await AssertNoticesAsync(accepted: false);
        Assert.Equal((0L, 0L), await CountAsync());

        await migrator.MigrateAsync(migrations[last], Ct);
        await AssertNoticesAsync(accepted: true);
        Assert.Equal((1L, 2L), await CountAsync());

        async Task AssertNoticesAsync(bool accepted)
        {
            var organizationId = Guid.NewGuid();
            if (accepted)
            {
                // El de Plataforma va sin organización, se deje desde donde se deje; el otro, solo a nombre de la propia, con una marca por vez.
                Assert.True(await SendAsync(Recheck, caller: null, scope: null));
                Assert.True(await SendAsync(Recheck, organizationId, scope: null));
                Assert.True(await SendAsync(Check, organizationId, organizationId));
                Assert.Equal((true, false), (await HoldAsync(Check, organizationId), await HoldAsync(Check, organizationId)));
                // Al recuperar la cola, la marca pasa al aviso nuevo aunque la otra no haya vencido, y de ahí en más vale esa.
                Assert.Equal((true, false), (await HoldAsync(Check, organizationId, "replace"), await HoldAsync(Check, organizationId)));
            }
            else
            {
                foreach (var contract in new[] { Check, Recheck })
                {
                    var unknown = await Assert.ThrowsAsync<PostgresException>(() => SendAsync(contract, organizationId,
                        contract == Check ? organizationId : null));
                    Assert.Contains("Invalid queue contract", unknown.MessageText, StringComparison.Ordinal);
                }
                Assert.Contains("Invalid turn scope", (await Assert.ThrowsAsync<PostgresException>(() => HoldAsync(Check, organizationId))).MessageText,
                    StringComparison.Ordinal);
                Assert.Contains("Invalid turn duration", (await Assert.ThrowsAsync<PostgresException>(
                    () => HoldAsync(PreviousTurn, organizationId, "replace"))).MessageText, StringComparison.Ordinal);
            }

            await Assert.ThrowsAsync<PostgresException>(() => SendAsync(Recheck, organizationId, organizationId));
            await Assert.ThrowsAsync<PostgresException>(() => SendAsync(Check, organizationId, Guid.NewGuid()));
            Assert.True(await SendAsync(PreviousOrganization, organizationId, organizationId));
            Assert.Equal((true, false), (await HoldAsync(PreviousTurn, organizationId), await HoldAsync(PreviousTurn, organizationId)));
            // Las dos funciones con las que la versión anterior recorre las difusiones siguen en su lugar.
            await using var sweep = admin.CreateCommand("""
                SELECT count(*) FROM pg_proc WHERE proname IN
                    ('list_whatsapp_organizations_with_due_broadcasts', 'list_whatsapp_organizations_with_broadcast_work')
                """);
            Assert.Equal(2L, await sweep.ExecuteScalarAsync(Ct));
        }

        async Task<(long Functions, long Indexes)> CountAsync()
        {
            await using var command = admin.CreateCommand("""
                SELECT (SELECT count(*) FROM pg_proc WHERE proname = 'list_whatsapp_organizations_with_open_broadcasts'),
                       (SELECT count(*) FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid WHERE i.indisvalid
                          AND c.relname IN ('IX_WhatsAppBroadcastRecipients_Queued', 'IX_WhatsAppBroadcastRecipients_Sent'))
                """);
            await using var row = await command.ExecuteReaderAsync(Ct);
            Assert.True(await row.ReadAsync(Ct));
            return (row.GetInt64(0), row.GetInt64(1));
        }

        Task<bool> SendAsync(string contract, Guid? caller, Guid? scope) => RunAsync(caller, """
            SELECT messaging.route_message('whatsapp', $1, $2, convert_to(jsonb_build_object('TenantId', $2)::text, 'UTF8'), interval '0')
            """, contract, scope);

        Task<bool> HoldAsync(string contract, Guid organizationId, string operation = "enqueue") => RunAsync(organizationId, $"""
            SELECT messaging.hold_turn('whatsapp', $1, $2, 0, gen_random_uuid(), '{operation}', interval '0', interval '30 minutes')
            """, contract, organizationId);

        async Task<bool> RunAsync(Guid? caller, string sql, string contract, Guid? scope)
        {
            await using var session = new NpgsqlConnection(isolated.RuntimeConnectionString);
            await session.OpenAsync(Ct);
            await using var tx = await session.BeginTransactionAsync(Ct);
            await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", session, tx);
            enter.Parameters.AddWithValue(caller?.ToString() ?? string.Empty);
            await enter.ExecuteNonQueryAsync(Ct);
            await using var command = new NpgsqlCommand(sql, session, tx);
            command.Parameters.AddWithValue(contract);
            command.Parameters.Add(new NpgsqlParameter { Value = (object?)scope ?? DBNull.Value, NpgsqlDbType = NpgsqlDbType.Uuid });
            var accepted = Assert.IsType<bool>(await command.ExecuteScalarAsync(Ct));
            await tx.CommitAsync(Ct);
            return accepted;
        }
    }
}
