using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// KAN-706: el Down de <c>WhatsAppTurns</c> se niega con un chat que espera su turno (<c>NextAttemptAtUtc</c>), porque la
/// versión anterior no lo vería, y vuelve atrás sin ninguno; después la base sube otra vez hasta la última.
/// </summary>
public sealed class WhatsAppTurnsMigrationTests
{
    [Fact]
    public async Task Down_refuses_a_chat_waiting_for_its_turn_and_goes_back_without_one()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        using var client = isolated.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(isolated, client, ct);
        var tenantId = await OrganizationJourney.StageAsync(isolated, owner, "Turnos " + Guid.NewGuid().ToString("N")[..8], ct);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppTurns", StringComparison.Ordinal));
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(migrations[index], ct);
        var (channelId, chatId, suffix) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.NewGuid().ToString("N")[..8]);
        await RunAsync("""
            INSERT INTO identity."WhatsAppChannels" ("Id", "OrganizationId", "PhoneNumberId", "WabaId", "Status", "Coexistence", "Source",
                "ConsultationsEnabled", "UsageTimeZoneId", "EncryptedToken", "ConnectedAtUtc", "CreatedAtUtc")
            VALUES (@channel, @tenant, 'pn-' || @suffix, 'waba-' || @suffix, 'Connected', true, 'Signup', false,
                'America/Argentina/Buenos_Aires', '\x01'::bytea, now(), now());
            INSERT INTO tenant."WhatsAppChats" ("Id", "TenantId", "ChannelId", "Inbox", "WaId", "StartedAtUtc", "LastMessageAtUtc",
                "AwaitingReply", "NextAttemptAtUtc")
            VALUES (@chat, @tenant, @channel, 'Customers', '+5491134567890', now(), now(), true, now());
            """);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1], ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));

        await RunAsync("""UPDATE tenant."WhatsAppChats" SET "NextAttemptAtUtc" = NULL WHERE "Id" = @chat""");
        await migrator.MigrateAsync(migrations[index - 1], ct);
        Assert.DoesNotContain(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));
        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.False(db.Database.HasPendingModelChanges());

        // Como la app: el dueño pasa por la RLS forzada, así que entra a la organización.
        async Task RunAsync(string sql)
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant::text, false);" + sql, connection);
            command.Parameters.AddWithValue("tenant", tenantId);
            command.Parameters.AddWithValue("channel", channelId);
            command.Parameters.AddWithValue("chat", chatId);
            command.Parameters.AddWithValue("suffix", suffix);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
