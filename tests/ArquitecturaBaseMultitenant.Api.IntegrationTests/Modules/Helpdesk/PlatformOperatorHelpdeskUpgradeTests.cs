using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Una instalación que se actualiza ofrece la bandeja a quien administra operadores, también si es la única cuenta.</summary>
public sealed class PlatformOperatorHelpdeskUpgradeTests
{
    private const string Reason = "Platform operator helpdesk permissions upgrade";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Upgrade_grants_only_missing_permissions_to_operator_administrators_and_preserves_later_revocations()
    {
        await using var designTime = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        var migrations = designTime.Database.GetMigrations().ToArray();
        var upgrade = Assert.Single(migrations, id => id.EndsWith("_PlatformOperatorHelpdeskPermissions", StringComparison.Ordinal));
        var previous = migrations[Array.IndexOf(migrations, upgrade) - 1];

        await using var factory = ApiFactory.ForMigrationBeforeBankEntities();
        await factory.InitializeAsync();
        var admin = await RegisterAsync(factory, [PlatformPermissions.Accounts.Read, PlatformPermissions.Operators.Manage]);
        var partial = await RegisterAsync(factory, [PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read]);
        var reader = await RegisterAsync(factory, [PlatformPermissions.Accounts.Read]);
        var complete = await RegisterAsync(factory, [PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read,
            PlatformPermissions.Helpdesk.Manage]);

        // Una baja anterior pesa más que el reparto. Sin lectura tampoco llega la gestión, que la incluye.
        var withdrawn = await RegisterAsync(factory, [PlatformPermissions.Operators.Manage]);
        await RecordAsync(factory, withdrawn, [PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read,
            PlatformPermissions.Helpdesk.Manage], [PlatformPermissions.Operators.Manage]);
        var withoutManage = await RegisterAsync(factory, [PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read]);
        await RecordAsync(factory, withoutManage, [PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read,
            PlatformPermissions.Helpdesk.Manage], [PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read]);
        var withoutRead = await RegisterAsync(factory, [PlatformPermissions.Operators.Manage]);
        await RecordAsync(factory, withoutRead, [PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read],
            [PlatformPermissions.Operators.Manage]);
        // Perder otro permiso, o haber recibido este, no frena el reparto.
        await RecordAsync(factory, admin, [PlatformPermissions.Operators.Manage, PlatformPermissions.Modules.Read],
            [PlatformPermissions.Operators.Manage]);
        await RecordAsync(factory, partial, [PlatformPermissions.Operators.Manage],
            [PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read]);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(previous, Ct);
        await migrator.MigrateAsync(upgrade, Ct);

        await AssertPermissionsAsync(db, admin, [PlatformPermissions.Accounts.Read, PlatformPermissions.Operators.Manage,
            PlatformPermissions.Helpdesk.Read, PlatformPermissions.Helpdesk.Manage]);
        await AssertPermissionsAsync(db, partial, [PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read,
            PlatformPermissions.Helpdesk.Manage]);
        await AssertPermissionsAsync(db, reader, [PlatformPermissions.Accounts.Read]);
        await AssertPermissionsAsync(db, complete, [PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read,
            PlatformPermissions.Helpdesk.Manage]);
        await AssertWithdrawnAsync();

        await migrator.MigrateAsync(previous, Ct);
        await migrator.MigrateAsync(upgrade, Ct);
        await AssertWithdrawnAsync();
        var events = await db.SecurityEvents.AsNoTracking().Where(row => row.Reason == Reason).ToArrayAsync(Ct);
        Assert.Equal(2, events.Length);
        AssertAudit(Assert.Single(events, row => row.TargetAccountId == admin),
            [PlatformPermissions.Helpdesk.Manage, PlatformPermissions.Helpdesk.Read]);
        AssertAudit(Assert.Single(events, row => row.TargetAccountId == partial), [PlatformPermissions.Helpdesk.Manage]);

        // El seeder que prueba la revocación usa el esquema completo de la versión actual.
        await migrator.MigrateAsync(cancellationToken: Ct);
        await PlatformOperators.GrantAsync(factory.Services, admin, [PlatformPermissions.Accounts.Read, PlatformPermissions.Operators.Manage,
            PlatformPermissions.Helpdesk.Read], Ct);
        await RecordAsync(factory, admin, [PlatformPermissions.Accounts.Read, PlatformPermissions.Operators.Manage,
            PlatformPermissions.Helpdesk.Read, PlatformPermissions.Helpdesk.Manage],
            [PlatformPermissions.Accounts.Read, PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read]);
        for (var repeat = 0; repeat < 2; repeat++)
        {
            await migrator.MigrateAsync(previous, Ct);
            await migrator.MigrateAsync(cancellationToken: Ct);
        }
        await factory.Services.SeedDatabaseAsync(Ct);
        using var restart = factory.WithWebHostBuilder(_ => { });
        await restart.Services.SeedDatabaseAsync(Ct);
        await AssertPermissionsAsync(db, admin, [PlatformPermissions.Accounts.Read, PlatformPermissions.Operators.Manage,
            PlatformPermissions.Helpdesk.Read]);
        await AssertWithdrawnAsync();
        Assert.Equal(2, await db.SecurityEvents.CountAsync(row => row.Reason == Reason, Ct));

        async Task AssertWithdrawnAsync()
        {
            await AssertPermissionsAsync(db, withdrawn, [PlatformPermissions.Operators.Manage]);
            await AssertPermissionsAsync(db, withoutManage, [PlatformPermissions.Operators.Manage, PlatformPermissions.Helpdesk.Read]);
            await AssertPermissionsAsync(db, withoutRead, [PlatformPermissions.Operators.Manage]);
        }
    }

    /// <summary>El mismo evento que deja otra persona al cambiar los permisos desde Operadores.</summary>
    private static async Task RecordAsync(ApiFactory factory, Guid account, string[] before, string[] after)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var entry = SecurityEvent.ForPlatformOperatorAdministration(SecurityEventType.PlatformOperatorPermissionsChanged,
            Guid.CreateVersion7(), account, "Cambio de tareas", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime)
            .WithEvidence(PlatformOperatorChanges.Between(before, after), null);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(entry);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    private static async Task<Guid> RegisterAsync(ApiFactory factory, string[] permissions)
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, permissions, Ct);
        return account.UserId;
    }

    private static async Task AssertPermissionsAsync(ApplicationDbContext db, Guid userId, string[] expected)
    {
        var row = await db.PlatformPermissionAssignments.AsNoTracking().SingleAsync(value => value.UserId == userId, Ct);
        Assert.Equal(expected, row.Permissions);
    }

    private static void AssertAudit(SecurityEvent entry, string[] permissions)
    {
        Assert.Equal(SecurityEventType.PlatformOperatorPermissionsChanged, entry.Type);
        Assert.Equal(AuditActorKind.System, entry.ActorKind);
        Assert.Equal(Guid.Empty, entry.ActorId);
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal(permissions, changes.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        foreach (var permission in permissions)
        {
            var change = changes.RootElement.GetProperty(permission);
            Assert.False(change.GetProperty("before").GetBoolean());
            Assert.True(change.GetProperty("after").GetBoolean());
        }
    }
}
