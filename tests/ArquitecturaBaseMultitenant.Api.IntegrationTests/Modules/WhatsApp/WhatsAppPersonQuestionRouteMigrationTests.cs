using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using NpgsqlTypes;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Las rutas de la pregunta de un empleado: su cola, su ámbito y una reversión que no pierde trabajo ni las demás rutas.</summary>
public sealed class WhatsAppPersonQuestionRouteMigrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly (string Contract, bool Platform)[] Routes =
        [("whatsapp.ask-person-question", false), ("whatsapp.deliver-person-answer", false), ("whatsapp.resume-person-question", true)];

    [Fact]
    public async Task Each_contract_keeps_its_queue_and_scope_and_the_rollback_refuses_to_lose_work()
    {
        await using var isolated = ApiFactory.WithOwnServer();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppPersonQuestionRoutes", StringComparison.Ordinal));
        Assert.True(index > 0);
        await migrator.MigrateAsync(migrations[index], Ct);
        await using var admin = NpgsqlDataSource.Create(isolated.AdminConnectionString);
        await using var runtime = NpgsqlDataSource.Create(isolated.RuntimeConnectionString);
        await using (var activate = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local') ON CONFLICT DO NOTHING;
            UPDATE dispatch.routes SET generation = generation + 1, rabbit = true, origin = 'local' WHERE family IN ('whatsapp', 'whatsappassistant', 'helpdesk')
            """)) await activate.ExecuteNonQueryAsync(Ct);

        var tenant = Guid.NewGuid();
        foreach (var (contract, platform) in Routes)
        {
            Assert.True(await RouteAsync("whatsappassistant", contract, tenant, platform ? null : tenant));
            await RejectAsync("Invalid dispatch scope", "whatsappassistant", contract, platform ? tenant : Guid.NewGuid());
            await RejectAsync("Invalid queue contract", "whatsapp", contract, platform ? null : tenant);
        }
        // También se permite desde Personal, que corre en su propio espacio.
        Assert.True(await RouteAsync("whatsappassistant", "whatsapp.resume-person-question", Guid.NewGuid(), null));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1], Ct));
        Assert.Contains("pending work", refused.MessageText, StringComparison.Ordinal);
        await using (var clear = admin.CreateCommand("DELETE FROM dispatch.dispatch_events WHERE contract LIKE 'whatsapp.%-person-%'"))
            Assert.Equal(4, await clear.ExecuteNonQueryAsync(Ct));
        await migrator.MigrateAsync(migrations[index - 1], Ct);
        foreach (var (contract, platform) in Routes) await RejectAsync("Invalid queue contract", "whatsappassistant", contract, platform ? null : tenant);
        Assert.True(await RouteAsync("whatsappassistant", "whatsapp.run-assistant-turns", tenant, tenant));
        Assert.True(await RouteAsync("whatsapp", "whatsapp.recheck-broadcasts", tenant, null));
        Assert.True(await RouteAsync("helpdesk", "helpdesk.sync-requests", tenant, tenant));
        await migrator.MigrateAsync(migrations[index], Ct);
        Assert.True(await RouteAsync("whatsappassistant", "whatsapp.ask-person-question", tenant, tenant));

        async Task RejectAsync(string error, string family, string contract, Guid? scope)
        {
            var rejection = await Assert.ThrowsAsync<PostgresException>(() => RouteAsync(family, contract, tenant, scope));
            Assert.Contains(error, rejection.MessageText, StringComparison.Ordinal);
        }

        async Task<bool> RouteAsync(string family, string contract, Guid caller, Guid? scope)
        {
            await using var command = runtime.CreateCommand("""
                WITH caller AS MATERIALIZED (SELECT set_config('app.tenant_id', $1, true))
                SELECT messaging.route_message($2, $3, $4, convert_to(jsonb_build_object('TenantId', $4)::text, 'UTF8'), interval '0') FROM caller
                """);
            command.Parameters.AddWithValue(caller.ToString());
            command.Parameters.AddWithValue(family);
            command.Parameters.AddWithValue(contract);
            command.Parameters.Add(new NpgsqlParameter { Value = (object?)scope ?? DBNull.Value, NpgsqlDbType = NpgsqlDbType.Uuid });
            return Assert.IsType<bool>(await command.ExecuteScalarAsync(Ct));
        }
    }
}
