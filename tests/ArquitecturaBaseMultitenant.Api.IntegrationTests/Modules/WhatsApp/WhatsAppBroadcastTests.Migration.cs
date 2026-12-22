using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppBroadcastTests
{
    [Fact]
    public async Task Broadcast_trigger_follows_the_route_and_prevents_schema_rollback_while_pending()
    {
        await using var isolated = ApiFactory.WithOwnServer();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_BroadcastDispatchRoute", StringComparison.Ordinal));
        Assert.True(index > 0);
        await migrator.MigrateAsync(migrations[index - 1], Ct);
        await using var admin = NpgsqlDataSource.Create(isolated.AdminConnectionString);
        await using var activate = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local');
            UPDATE dispatch.routes SET generation=2, rabbit=true, origin='local' WHERE family='whatsapp'
            """);
        await activate.ExecuteNonQueryAsync(Ct);

        var tenant = Guid.NewGuid();
        var broadcast = Guid.NewGuid();
        Assert.False(await SendAsync(tenant, broadcast));
        await migrator.MigrateAsync(migrations[index], Ct);
        await Assert.ThrowsAsync<PostgresException>(() => SendAsync(Guid.NewGuid(), broadcast));
        await Assert.ThrowsAsync<PostgresException>(() => SendAsync(tenant, Guid.Empty));
        Assert.True(await SendAsync(tenant, broadcast));
        await using var pending = admin.CreateCommand("""
            SELECT count(*)=1 AND bool_and(delivery_at>now() AND tenant_id=$1 AND route_generation=2
                AND (convert_from(payload,'UTF8')::jsonb->>'Closing')::boolean)
            FROM dispatch.dispatch_events WHERE contract='whatsapp.trigger-broadcast' AND queue='whatsapp'
            """);
        pending.Parameters.AddWithValue(tenant);
        Assert.Equal(true, await pending.ExecuteScalarAsync(Ct));

        await using var reverse = admin.CreateCommand("UPDATE dispatch.routes SET generation=3, rabbit=false WHERE family='whatsapp'");
        Assert.Equal(1, await reverse.ExecuteNonQueryAsync(Ct));
        Assert.False(await SendAsync(tenant, broadcast));
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1], Ct));
        Assert.Contains("Drain broadcast triggers", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(true, await pending.ExecuteScalarAsync(Ct));

        async Task<bool> SendAsync(Guid scope, Guid id)
        {
            await using var session = new NpgsqlConnection(isolated.RuntimeConnectionString);
            await session.OpenAsync(Ct);
            await using var tx = await session.BeginTransactionAsync(Ct);
            await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id',$1,true)", session, tx);
            enter.Parameters.AddWithValue(tenant.ToString());
            await enter.ExecuteNonQueryAsync(Ct);
            await using var send = new NpgsqlCommand("""
                SELECT messaging.route_message('whatsapp','whatsapp.trigger-broadcast',$1,
                    convert_to(jsonb_build_object('TenantId',$1::uuid,'BroadcastId',$2::uuid,'ScheduleRevision',1,'Closing',true)::text,'UTF8'),
                    interval '1 day')
                """, session, tx);
            send.Parameters.AddWithValue(scope);
            send.Parameters.AddWithValue(id);
            var routed = Assert.IsType<bool>(await send.ExecuteScalarAsync(Ct));
            await tx.CommitAsync(Ct);
            return routed;
        }
    }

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

        // El caso anterior verifica el disparo real. Acá el Down debe encontrar la programación, sin rutas activas.
        var signals = new WhatsAppOrganizationInboundTests.WaitingNoticeQueue();
        await using var original = WhatsAppAttentionJourney.Host(isolated, new FakeGraph(), templates: new FakeTemplates());
        await using var host = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IMessageQueue>(signals))));
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, owner, Ct);
        var id = await StageDueBroadcastAsync(host, owner, anonymous, "Promo persistida", "promo_persistida",
            WhatsAppAttentionJourney.NewPhone());
        Assert.NotEmpty(signals.Inbound);
        // El alta de la plantilla también impide revertir WhatsAppTemplateOperations. Probamos solo el Down de
        // ventanas sobre la difusión real y liberamos sus bloqueos antes de volver a consultarla por la Api.
        var down = migrator.GenerateScript(migrations[index], migrations[index - 1], MigrationsSqlGenerationOptions.NoTransactions);
        await using var session = new NpgsqlConnection(isolated.AdminConnectionString);
        await session.OpenAsync(Ct);
        await using var tx = await session.BeginTransactionAsync(Ct);
        await using var command = new NpgsqlCommand(down, session, tx);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Ct));
        await tx.RollbackAsync(Ct);
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains("Broadcast windows", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(1, (await DetailAsync(owner, id)).GetProperty("broadcast").GetProperty("scheduleRevision").GetInt32());
    }
}
