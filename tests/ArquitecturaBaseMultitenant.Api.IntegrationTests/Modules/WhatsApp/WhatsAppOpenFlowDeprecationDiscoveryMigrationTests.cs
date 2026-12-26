using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// La función que busca al arrancar los retiros de Flows sin terminar (trabajo 13) entra y sale sin tocar nada. Los pendientes están en los
/// vínculos y la versión anterior los sigue buscando con su propia función: volver atrás no pierde ninguno (ADR 0060).
/// </summary>
public sealed class WhatsAppOpenFlowDeprecationDiscoveryMigrationTests
{
    private const string Open = "list_whatsapp_organizations_with_open_flow_deprecations";

    private static readonly DateTime NowUtc = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_discovery_comes_and_goes_and_only_returns_the_ids_of_organizations_with_something_open()
    {
        await using var isolated = ApiFactory.WithOwnServer();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppOpenFlowDeprecationDiscovery", StringComparison.Ordinal));
        Assert.True(index > 0);

        // Dos con algo abierto, y dos sin nada que hacer: en uso sin fecha, y ya retirado.
        var retiring = await SeedAsync(isolated, binding => Assert.True(binding.MarkRetired(NowUtc).IsSuccess));
        var deferred = await SeedAsync(isolated, binding => Assert.True(binding.DeferDeprecationCheck(NowUtc.AddMinutes(15), NowUtc).IsSuccess));
        await SeedAsync(isolated, _ => { });
        await SeedAsync(isolated, binding =>
        {
            Assert.True(binding.MarkRetired(NowUtc).IsSuccess);
            Assert.True(binding.CompleteDeprecation(binding.ReserveDeprecation(NowUtc, TimeSpan.FromMinutes(5)).Value,
                WhatsAppFlowDeprecationOutcome.Deprecated, NowUtc).IsSuccess);
        });
        Guid[] expected = [.. new[] { retiring, deferred }.OrderBy(id => id.ToString("N"), StringComparer.Ordinal)];

        await migrator.MigrateAsync(migrations[index], Ct);
        Assert.Equal(expected, await ListAsync(isolated, after: null, limit: 10));
        Assert.Equal([expected[0]], await ListAsync(isolated, after: null, limit: 1));
        Assert.Equal([expected[1]], await ListAsync(isolated, after: expected[0], limit: 1));
        Assert.Equal((true, false, true), await GrantsAsync(isolated));

        await migrator.MigrateAsync(migrations[index - 1], Ct);
        var missing = await Assert.ThrowsAsync<PostgresException>(() => ListAsync(isolated, after: null, limit: 10));
        Assert.Equal(PostgresErrorCodes.UndefinedFunction, missing.SqlState);
        // La de la versión anterior sigue en las dos, con los mismos vínculos.
        Assert.Equal(2L, await PendingAsync(isolated));

        await migrator.MigrateAsync(migrations[index], Ct);
        Assert.Equal(expected, await ListAsync(isolated, after: null, limit: 10));
        Assert.Equal(2L, await PendingAsync(isolated));
    }

    private static async Task<Guid> SeedAsync(ApiFactory isolated, Action<WhatsAppFlowBinding> prepare)
    {
        var tenant = Tenant.CreateBusiness("Retiro", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        var binding = WhatsAppFlowDeprecationTests.PublishedBinding("waba-" + Guid.NewGuid().ToString("N")[..8], "88", NowUtc);
        prepare(binding);
        await using var scope = isolated.Services.CreateAsyncScope();
        using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        var saved = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().AddRange(tenant, binding);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return tenant.Id;
    }

    /// <summary>Como la llama la Api: con su rol, sin ninguna organización en la sesión.</summary>
    private static async Task<Guid[]> ListAsync(ApiFactory isolated, Guid? after, int limit)
    {
        await using var connection = new NpgsqlConnection(isolated.RuntimeConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand($"SELECT array_agg(id) FROM tenant.{Open}($1, $2) AS id", connection);
        command.Parameters.AddWithValue(NpgsqlDbType.Uuid, (object?)after ?? DBNull.Value);
        command.Parameters.AddWithValue(limit);
        return await command.ExecuteScalarAsync(Ct) as Guid[] ?? [];
    }

    private static async Task<(bool Definer, bool Everyone, bool Api)> GrantsAsync(ApiFactory isolated)
    {
        await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand($"""
            SELECT p.prosecdef, EXISTS (SELECT FROM aclexplode(p.proacl) a WHERE a.grantee = 0), has_function_privilege('mt_app', p.oid, 'EXECUTE')
            FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname = 'tenant' AND p.proname = '{Open}'
            """, connection);
        await using var row = await command.ExecuteReaderAsync(Ct);
        Assert.True(await row.ReadAsync(Ct));
        return (row.GetBoolean(0), row.GetBoolean(1), row.GetBoolean(2));
    }

    private static async Task<long> PendingAsync(ApiFactory isolated)
    {
        await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM pg_proc WHERE proname = 'list_whatsapp_organizations_with_due_flow_deprecations')
                 + (SELECT count(*) FROM tenant."WhatsAppFlowBindings" WHERE "DeprecationState" = 'Pending')
            """, connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }
}
