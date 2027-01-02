using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>
/// El canal de la auditoría: la versión anterior sigue guardando sin nombrarlo, el Down vuelve atrás si ninguna entrada lo tiene y se
/// niega antes que perderlo, con la RLS forzada.
/// </summary>
public sealed class AuditEntryChannelMigrationTests
{
    private const string Previous = "20270102040603_ClassificationGenerations";
    private const string Column = "20270102050642_AuditEntryChannel";
    private const string Index = "20270102050733_AuditEntryChannelIndex";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_previous_version_keeps_writing_and_down_refuses_to_lose_a_channel()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var client = isolated.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(isolated, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(isolated, owner, "Canal " + Guid.NewGuid().ToString("N")[..8], Ct);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(Previous, Ct);
        Assert.False(await ScalarAsync<bool>("SELECT EXISTS (SELECT FROM information_schema.columns WHERE table_schema = 'tenant' AND table_name = 'AuditEntries' AND column_name = 'Channel')"));
        Assert.True(await ForcedAsync());
        await migrator.MigrateAsync(Index, Ct);
        Assert.True(await ScalarAsync<bool>("SELECT indisvalid FROM pg_index WHERE indexrelid = 'tenant.\"IX_AuditEntries_Channel\"'::regclass"));

        // La versión que convive inserta sin la columna.
        const string insert = """INSERT INTO tenant."AuditEntries" ("TenantId", "Id", "ActorKind", "Action", "EntityType", "EntityId", "Changes", "OccurredAtUtc" """;
        await ExecuteAsync(insert + """) VALUES (@tenant, gen_random_uuid(), 'System', 'Updated', 'Member', gen_random_uuid(), '{}', now())""", tenantId);
        await migrator.MigrateAsync(Previous, Ct);
        await migrator.MigrateAsync(Index, Ct);
        await ExecuteAsync(insert + """, "Channel") VALUES (@tenant, gen_random_uuid(), 'System', 'Updated', 'Member', gen_random_uuid(), '{}', now(), 'WhatsApp')""", tenantId);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Previous, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(Column, await db.Database.GetAppliedMigrationsAsync(Ct));
        Assert.True(await ForcedAsync());
        Assert.False(db.Database.HasPendingModelChanges());

        Task<bool> ForcedAsync() => ScalarAsync<bool>("SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant.\"AuditEntries\"'::regclass");

        async Task<T> ScalarAsync<T>(string sql)
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand(sql, connection);
            return (T)(await command.ExecuteScalarAsync(Ct))!;
        }

        async Task ExecuteAsync(string sql, Guid tenant)
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(Ct);
            await using (var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection))
            {
                enter.Parameters.AddWithValue("tenant", tenant.ToString());
                await enter.ExecuteNonQueryAsync(Ct);
            }
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("tenant", tenant);
            Assert.Equal(1, await command.ExecuteNonQueryAsync(Ct));
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
