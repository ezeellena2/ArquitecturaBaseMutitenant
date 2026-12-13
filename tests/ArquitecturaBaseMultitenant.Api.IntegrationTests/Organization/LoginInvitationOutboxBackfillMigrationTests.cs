using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>
/// KAN-63: <c>identity.LoginInvitations.OutboxMessageId</c> se carga en su propia migración, después de la que agrega la
/// columna (guía de migración). Esa retiene ACCESS EXCLUSIVE hasta el commit, y recorrer ahí todas las organizaciones dejaba
/// esperando toda lectura de la tabla. Una invitación pendiente que ya estaba antes de la columna queda con su mensaje de la
/// cola, y el backfill corre aunque otra transacción esté leyendo la tabla.
/// </summary>
public sealed class LoginInvitationOutboxBackfillMigrationTests
{
    private const string BeforeColumn = "20261201004837_DropOutboxDueAndNarrowOrderingIndex";
    private const string Column = "20261201034022_OutboxAndLoginInvitationRetention";
    private const string Backfill = "20261201034030_LoginInvitationOutboxBackfill";

    [Fact]
    public async Task Pending_invitation_from_before_the_column_gets_its_outbox_message_in_its_own_migration_without_blocking_readers()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        using var client = isolated.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var owner = await AccountJourney.RegisterAsync(isolated, client, ct);
        var tenantId = await OrganizationJourney.StageAsync(isolated, owner, "Relleno " + Guid.NewGuid().ToString("N")[..8], ct);
        await AccountJourney.AuthorizeAsync(client, "business", ct, tenantId);
        var (invitationId, outboxId) = await InviteMemberAsync();

        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        dbOptions.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(dbOptions.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();

        // La invitación pendiente queda sembrada antes de la columna, y la migración que la agrega no recorre las organizaciones.
        await migrator.MigrateAsync(BeforeColumn, ct);
        await migrator.MigrateAsync(Column, ct);
        Assert.Null(await LoginOutboxAsync());

        // El backfill no pide un bloqueo que espere a quien lee: con un lector abierto, termina igual (lock_timeout de 5 s).
        await using (var reader = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await reader.OpenAsync(ct);
            await using var reading = await reader.BeginTransactionAsync(ct);
            await using (var read = new NpgsqlCommand("""SELECT count(*) FROM identity."LoginInvitations";""", reader, reading))
                await read.ExecuteScalarAsync(ct);
            await migrator.MigrateAsync(Backfill, ct);
            await reading.CommitAsync(ct);
        }

        Assert.Equal(outboxId, await LoginOutboxAsync());
        await migrator.MigrateAsync(null, ct);
        Assert.Equal(outboxId, await LoginOutboxAsync());

        async Task<(Guid InvitationId, Guid OutboxId)> InviteMemberAsync()
        {
            using var issued = await AccountJourney.PostAsync(client, "/api/users/invitations", new
            {
                email = $"relleno-migracion-{Guid.NewGuid():N}@example.test",
                roleIds = Array.Empty<Guid>(),
                companies = Array.Empty<object>(),
            }, ct);
            Assert.True(issued.StatusCode == HttpStatusCode.Created, await issued.Content.ReadAsStringAsync(ct));
            using var json = JsonDocument.Parse(await issued.Content.ReadAsStringAsync(ct));
            var id = json.RootElement.GetProperty("invitationId").GetGuid();
            await using var scope = isolated.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var invitation = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Invitations.AsNoTracking()
                .SingleAsync(value => value.Id == id, ct);
            return (id, Assert.IsType<Guid>(invitation.OutboxMessageId));
        }

        async Task<Guid?> LoginOutboxAsync()
        {
            await using var connection = new NpgsqlConnection(isolated.AdminConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand(
                """SELECT "OutboxMessageId" FROM identity."LoginInvitations" WHERE "InvitationId" = @id;""", connection);
            command.Parameters.AddWithValue("id", invitationId);
            return await command.ExecuteScalarAsync(ct) switch
            {
                Guid value => value,
                DBNull => null,
                var other => throw new InvalidOperationException($"The pending invitation is not in LoginInvitations: {other}."),
            };
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
