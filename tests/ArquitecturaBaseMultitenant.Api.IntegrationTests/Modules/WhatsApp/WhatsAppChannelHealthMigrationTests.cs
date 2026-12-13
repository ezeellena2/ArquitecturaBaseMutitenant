using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Las migraciones de la Tanda 17 (KAN-54 y KAN-52) de ida y vuelta: la exclusión de una cuenta de Meta con una sola dueña no
/// se agrega si ya hay dos, y la salud del número y la pausa de las difusiones no vuelven atrás si una difusión quedó en pausa,
/// que la versión anterior no sabría leer. Las dos se niegan antes de cualquier DDL y la RLS queda forzada.
/// </summary>
public sealed class WhatsAppChannelHealthMigrationTests
{
    private const string BeforeBoth = "20261201040539_WhatsAppPendingConversationIndex";
    private const string OwnerExclusion = "20261202125231_AddWhatsAppWabaOwnerExclusion";
    private const string HealthAndPause = "20261202125354_AddWhatsAppChannelHealthAndBroadcastPause";

    [Fact]
    public async Task Up_refuses_two_owners_of_an_account_and_Down_refuses_a_paused_broadcast()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        await using var host = WhatsAppAttentionJourney.Host(isolated, new FakeGraph());
        using var ownerA = WhatsAppAttentionJourney.Client(host);
        var (_, tenantA) = await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, ownerA, ct);
        using var ownerB = WhatsAppAttentionJourney.Client(host);
        var (_, tenantB) = await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, ownerB, ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(ownerA, number, ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();

        // Conectar el número deja un sobre de sincronización de plantillas, y el Down de la cola se niega a bajar con sobres
        // (ADR 0060): se vacían, así la vuelta atrás llega a las guardias que esta prueba mira.
        await db.Database.ExecuteSqlAsync($"""
            DO $$ DECLARE queue text; BEGIN
                FOR queue IN SELECT tablename FROM pg_catalog.pg_tables
                    WHERE schemaname = 'messaging' AND tablename LIKE 'wolverine\_queue\_%' LOOP
                    EXECUTE format('DELETE FROM messaging.%I', queue);
                END LOOP;
            END $$;
            """, ct);

        // Sin la exclusión, otra organización queda vigente en la misma cuenta: la exclusión no se agrega.
        await migrator.MigrateAsync(BeforeBoth, ct);
        Assert.False(await ExclusionExistsAsync());
        var copyId = Guid.CreateVersion7();
        await ExecuteAsync("""
            CREATE TEMP TABLE copied AS SELECT * FROM identity."WhatsAppChannels" WHERE "PhoneNumberId" = @number;
            UPDATE copied SET "Id" = @copy, "PhoneNumberId" = @number || '-b', "OrganizationId" = @tenantB;
            INSERT INTO identity."WhatsAppChannels" SELECT * FROM copied;
            """, command =>
        {
            command.Parameters.AddWithValue("number", number);
            command.Parameters.AddWithValue("copy", copyId);
            command.Parameters.AddWithValue("tenantB", tenantB);
        });
        var twoOwners = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(OwnerExclusion, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, twoOwners.SqlState);
        Assert.Equal("Cannot add EX_WhatsAppChannels_WabaId_Owner because an active WabaId is connected to more than one owner.", twoOwners.MessageText);
        Assert.False(await ExclusionExistsAsync());
        Assert.DoesNotContain(OwnerExclusion, await db.Database.GetAppliedMigrationsAsync(ct));

        // Con una sola dueña sube entera; una difusión en pausa no tiene cómo verse en el esquema anterior: la vuelta se niega.
        await ExecuteAsync("""DELETE FROM identity."WhatsAppChannels" WHERE "Id" = @copy""", command => command.Parameters.AddWithValue("copy", copyId));
        await migrator.MigrateAsync(HealthAndPause, ct);
        Assert.True(await ExclusionExistsAsync());
        await ExecuteAsync("""
            SELECT set_config('app.tenant_id', @tenant, false);
            INSERT INTO tenant."WhatsAppBroadcasts" ("TenantId", "Id", "AudienceKind", "CreatedAtUtc", "EstimatedCostAmount",
                "EstimatedCostCurrency", "Name", "Recipients", "Status", "TemplateId", "TemplateName", "Variables", "PausedAtUtc")
            VALUES (@tenantId, @broadcast, 'AllAccepting', now(), 0, (SELECT "Code" FROM platform."Currencies" ORDER BY "Code" LIMIT 1),
                'Promo en pausa', 0, 'Paused', @template, 'promo', '[]'::jsonb, now());
            """, command =>
        {
            command.Parameters.AddWithValue("tenant", tenantA.ToString());
            command.Parameters.AddWithValue("tenantId", tenantA);
            command.Parameters.AddWithValue("broadcast", Guid.CreateVersion7());
            command.Parameters.AddWithValue("template", Guid.CreateVersion7());
        });
        var paused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(OwnerExclusion, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, paused.SqlState);
        Assert.Equal("WhatsApp channel health or paused broadcast data cannot be represented by the previous schema.", paused.MessageText);
        Assert.Contains(HealthAndPause, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await BroadcastRlsForcedAsync());
        Assert.False(db.Database.HasPendingModelChanges());

        async Task ExecuteAsync(string sql, Action<NpgsqlCommand> bind)
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand(sql, connection);
            bind(command);
            await command.ExecuteNonQueryAsync(ct);
        }

        async Task<bool> ExclusionExistsAsync()
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand(
                "SELECT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'EX_WhatsAppChannels_WabaId_Owner')", connection);
            return (bool)(await command.ExecuteScalarAsync(ct))!;
        }

        async Task<bool> BroadcastRlsForcedAsync()
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand(
                "SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant.\"WhatsAppBroadcasts\"'::regclass", connection);
            return (bool)(await command.ExecuteScalarAsync(ct))!;
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
