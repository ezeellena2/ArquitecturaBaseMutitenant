using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>El reparto inicial de Trabajos conserva las asignaciones y su evidencia al volver a la versión anterior.</summary>
public sealed class PlatformOperatorJobsUpgradeTests
{
    private const string Reason = "Platform operator jobs permissions upgrade";
    private const string Read = PlatformPermissions.Jobs.Read;
    private const string Audit = PlatformPermissions.Audit.Read;
    private const string Manage = PlatformPermissions.Operators.Manage;
    private const string Accounts = PlatformPermissions.Accounts.Read;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Upgrade_grants_once_to_auditors_or_operator_managers_and_rollback_keeps_assignments_and_events()
    {
        await using var designTime = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        var migrations = designTime.Database.GetMigrations().ToArray();
        var upgrade = Assert.Single(migrations, id => id.EndsWith("_PlatformScheduledJobRuns", StringComparison.Ordinal));
        var previous = migrations[Array.IndexOf(migrations, upgrade) - 1];

        await using var factory = ApiFactory.ForSchemaMigration(backgroundJobs: false);
        await factory.InitializeAsync();
        var auditor = await RegisterAsync(factory, [Audit]);
        var manager = await RegisterAsync(factory, [Accounts, Manage]);
        var both = await RegisterAsync(factory, [Manage, Audit]);
        var neither = await RegisterAsync(factory, [Accounts]);
        var already = await RegisterAsync(factory, [Audit, Read]);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(previous, Ct);
        await migrator.MigrateAsync(upgrade, Ct);
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT has_sequence_privilege('mt_app', pg_get_serial_sequence('platform."ScheduledJobRuns"', 'Number'), 'USAGE') AS "Value"
            """).SingleAsync(Ct));

        var expected = new Dictionary<Guid, string[]>
        {
            [auditor] = [Audit, Read],
            [manager] = [Accounts, Manage, Read],
            [both] = [Manage, Audit, Read],
            [neither] = [Accounts],
            [already] = [Audit, Read],
        };
        var assignments = await AssertAssignmentsAsync(db, expected);
        var events = await AssertEventsAsync(db, [auditor, manager, both]);

        // Conservar Auditoría no debe volver a conceder lo revocado cuando se reaplica la migración.
        await PlatformOperators.GrantAsync(factory.Services, auditor, [Audit], Ct);
        expected[auditor] = [Audit];
        await AssertAssignmentsAsync(db, expected);

        await migrator.MigrateAsync(previous, Ct);
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT to_regclass('platform."ScheduledJobRuns"') IS NULL AS "Value"
            """).SingleAsync(Ct));
        Assert.Equal(assignments, await AssertAssignmentsAsync(db, expected));
        Assert.Equal(events, await AssertEventsAsync(db, [auditor, manager, both]));

        await migrator.MigrateAsync(upgrade, Ct);
        Assert.Equal(assignments, await AssertAssignmentsAsync(db, expected));
        Assert.Equal(events, await AssertEventsAsync(db, [auditor, manager, both]));

        await migrator.MigrateAsync(cancellationToken: Ct);
        // Las migraciones posteriores de Módulos, de Soporte y de los cambios de Trabajos alcanzan a los dos que administran operadores, sin alterar el reparto de la consulta.
        string[] later = ["platform.modules.read", "platform.modules.manage", "platform.helpdesk.read", "platform.helpdesk.manage",
            "platform.jobs.manage", "platform.jobs.run", "platform.jobs.inspect", "platform.jobs.review", "platform.jobs.recover"];
        expected[manager] = [Accounts, Manage, Read, .. later];
        expected[both] = [Manage, Audit, Read, .. later];
        Assert.Equal(assignments, await AssertAssignmentsAsync(db, expected));
        await PlatformOperators.GrantAsync(factory.Services, manager, [Accounts, Manage], Ct);
        await factory.Services.SeedDatabaseAsync(Ct);
        expected[manager] = [Accounts, Manage];
        await AssertAssignmentsAsync(db, expected);
        Assert.Equal(events, await AssertEventsAsync(db, [auditor, manager, both]));
    }

    private static async Task<Guid> RegisterAsync(ApiFactory factory, string[] permissions)
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, permissions, Ct);
        return account.UserId;
    }

    private static async Task<Guid[]> AssertAssignmentsAsync(ApplicationDbContext db, Dictionary<Guid, string[]> expected)
    {
        var assignments = await db.PlatformPermissionAssignments.AsNoTracking().OrderBy(row => row.Id).ToArrayAsync(Ct);
        foreach (var (id, permissions) in expected)
        {
            var assignment = Assert.Single(assignments, row => row.UserId == id);
            Assert.Equal(permissions, assignment.Permissions);
            Assert.True(await db.Users.AnyAsync(row => row.Id == id && row.IsPlatformOperator, Ct));
        }

        return assignments.Select(row => row.Id).ToArray();
    }

    private static async Task<Guid[]> AssertEventsAsync(ApplicationDbContext db, Guid[] recipients)
    {
        var events = await db.SecurityEvents.AsNoTracking().Where(row => row.Reason == Reason).OrderBy(row => row.Id).ToArrayAsync(Ct);
        Assert.Equal(recipients.Length, events.Length);
        foreach (var id in recipients)
        {
            var entry = Assert.Single(events, row => row.TargetAccountId == id);
            Assert.Equal(SecurityEventType.PlatformOperatorPermissionsChanged, entry.Type);
            Assert.Equal(AuditActorKind.System, entry.ActorKind);
            Assert.Equal(Guid.Empty, entry.ActorId);
            using var changes = JsonDocument.Parse(entry.Changes);
            var permission = Assert.Single(changes.RootElement.EnumerateObject());
            Assert.Equal(Read, permission.Name);
            Assert.False(permission.Value.GetProperty("before").GetBoolean());
            Assert.True(permission.Value.GetProperty("after").GetBoolean());
        }

        return events.Select(row => row.Id).ToArray();
    }
}
