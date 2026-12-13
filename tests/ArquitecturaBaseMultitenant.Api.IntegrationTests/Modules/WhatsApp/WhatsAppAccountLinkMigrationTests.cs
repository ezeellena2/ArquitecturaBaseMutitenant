using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppAccountLinkMigrationTests
{
    [Fact]
    public async Task Preserves_the_legacy_window_and_refuses_to_expose_an_unlinked_chat_on_rollback()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = ApiFactory.ForMigrationBeforeBankEntities();
        await factory.InitializeAsync();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        using var person = WhatsAppAttentionJourney.Client(host);
        var (account, organizationId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, person, ct);
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(person, numberId, ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var method = LoginMethod.CreatePhone(account.UserId, PhoneNumber.Create(phone).Value);
                method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-1));
                services.GetRequiredService<ILoginMethodRepository>().Add(method);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
        }
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, numberId, phone, "Abre la ventana del chat", ct);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppFormActions", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        var current = migrations[index];
        var migrator = db.GetService<IMigrator>();

        // Las colas creadas después de la migración que se prueba se niegan a bajar con sobres (ADR 0060), y el mensaje que
        // abrió la ventana deja uno en la cola de entrada: se vacían, así la vuelta atrás llega a la guardia de los chats.
        await db.Database.ExecuteSqlAsync($"""
            DO $$ DECLARE queue text; BEGIN
                FOR queue IN SELECT tablename FROM pg_catalog.pg_tables
                    WHERE schemaname = 'messaging' AND tablename LIKE 'wolverine\_queue\_%' LOOP
                    EXECUTE format('DELETE FROM messaging.%I', queue);
                END LOOP;
            END $$;
            """, ct);

        var rejected = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Contains("cannot be reverted with unlinked chats", rejected.MessageText);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
        await AssertRlsForcedAsync();

        DateTime inboundAtUtc;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await EnterOrganizationAsync();
            inboundAtUtc = await db.Database.SqlQuery<DateTime>($"""
                SELECT "LastInboundAtUtc" AS "Value" FROM engagement."WhatsAppConversationLinks" WHERE "BusinessTenantId" = {organizationId}
                """).SingleAsync(ct);
            Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE engagement."WhatsAppConversationLinks" SET "State" = 0 WHERE "BusinessTenantId" = {organizationId}
                """, ct));
            await transaction.CommitAsync(ct);
        }

        await migrator.MigrateAsync(previous, ct);
        await migrator.MigrateAsync(current, ct);
        await AssertRlsForcedAsync();
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await EnterOrganizationAsync();
            var restored = await db.Database.SqlQuery<DateTime>($"""
                SELECT "LastInboundAtUtc" AS "Value" FROM engagement."WhatsAppConversationLinks"
                WHERE "BusinessTenantId" = {organizationId} AND "State" = 0 AND "PendingCodeId" IS NULL
                """).SingleAsync(ct);
            Assert.Equal(inboundAtUtc, restored);
            await transaction.CommitAsync(ct);
        }

        Task<int> EnterOrganizationAsync() => db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT set_config('app.tenant_id', {organizationId.ToString("D")}, true)
            """, ct);

        async Task AssertRlsForcedAsync()
        {
            const string table = "engagement.\"WhatsAppConversationLinks\"";
            Assert.True(await db.Database.SqlQuery<bool>($"""
                SELECT relforcerowsecurity AS "Value" FROM pg_catalog.pg_class WHERE oid = CAST({table} AS regclass)
                """).SingleAsync(ct));
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
