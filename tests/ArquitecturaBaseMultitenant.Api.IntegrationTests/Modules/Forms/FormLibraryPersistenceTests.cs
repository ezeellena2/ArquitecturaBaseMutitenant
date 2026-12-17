using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormLibraryPersistenceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Templates_require_an_event_and_sealed_versions_keep_the_same_content_after_jsonb_round_trip()
    {
        const string reason = "Crear y publicar una plantilla de prueba";
        const string before = "20261212142202_FormActionDeliveryEvents";
        const string table = "platform.\"FormTemplateVersions\"";
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        await using var admin = AdminContext(isolated);
        var migrator = admin.GetService<IMigrator>();
        await migrator.MigrateAsync(before, Ct);
        Assert.False(await admin.Database.SqlQuery<bool>($"""SELECT to_regclass({table}) IS NOT NULL AS "Value" """).SingleAsync(Ct));
        await migrator.MigrateAsync(cancellationToken: Ct);

        var category = FormTemplateCategory.Create("Publicación de plantillas", 1).Value;
        var template = FormTemplate.Create("Visita", category.Id).Value;
        var currentTimeUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        var version = Assert.IsType<FormTemplateVersion>(template.Publish(null, reason, Guid.CreateVersion7(), currentTimeUtc)
            .Value.VersionToAdd);
        await using var scope = isolated.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(category, template, version);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct));
        Assert.False(await db.Set<FormTemplate>().AnyAsync(item => item.Id == template.Id, Ct));

        var saved = await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(category, template, version);
            db.SecurityEvents.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, reason, currentTimeUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        var draft = await db.Set<FormTemplate>().AsNoTracking().SingleAsync(item => item.Id == template.Id, Ct);
        var snapshot = await db.Set<FormTemplateVersion>().AsNoTracking().SingleAsync(item => item.Id == version.Id, Ct);
        Assert.Equal(version.ContentHash, FormTemplatePackage.Read(snapshot.Snapshot).ContentHash);
        Assert.Equal(version.ContentHash, FormTemplatePackage.Read(draft.Draft).ContentHash);
        Assert.Equal(snapshot.Id, draft.PublishedVersionId);
        Assert.Single(await db.SecurityEvents.AsNoTracking().Where(item => item.Reason == reason).ToArrayAsync(Ct));
        Assert.False(await db.Database.SqlQuery<bool>($"""
            SELECT has_table_privilege(current_user, {table}, 'UPDATE') AS "Value"
            """).SingleAsync(Ct));
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(before, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.True(await db.Set<FormTemplateVersion>().AnyAsync(item => item.Id == snapshot.Id, Ct));
        const string index = "tenant.\"IX_FormDefinitions_TenantId_SourceTemplateId\"";
        Assert.True(await admin.Database.SqlQuery<bool>($"""SELECT to_regclass({index}) IS NOT NULL AS "Value" """).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_template_source_is_visible_only_in_its_organization()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Origen propio");
        using var ownClient = owner;
        var (foreign, foreignTenant, _) = await FormsTestData.BusinessAsync(factory, "Otro origen");
        using var foreignClient = foreign;
        var sourceId = Guid.CreateVersion7();
        var form = FormDefinition.CreateFromTemplate("En mi organización", "ORIG", FormDraft.Empty(), sourceId, 1).Value;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            Assert.True((await unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Add(form);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }
        Assert.Equal(1, await CountSourceAsync(tenantId));
        Assert.Equal(0, await CountSourceAsync(foreignTenant));

        async Task<int> CountSourceAsync(Guid organizationId)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM tenant."FormDefinitions" WHERE "SourceTemplateId" = {sourceId}
                """).SingleAsync(Ct);
        }
    }

    [Fact]
    public async Task Existing_operator_managers_receive_the_permission_once_and_other_operators_keep_their_grants()
    {
        const string before = "20261212142302_FormTemplateSourceIndex";
        const string upgrade = "20261212142303_PlatformOperatorFormTemplatePermissions";
        const string reason = "Platform operator form template permissions upgrade";
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        using var managerClient = FormsTestData.Client(isolated);
        using var alreadyClient = FormsTestData.Client(isolated);
        using var readerClient = FormsTestData.Client(isolated);
        var manager = await AccountJourney.RegisterAsync(isolated, managerClient, Ct);
        var already = await AccountJourney.RegisterAsync(isolated, alreadyClient, Ct);
        var reader = await AccountJourney.RegisterAsync(isolated, readerClient, Ct);
        await PlatformOperators.GrantAsync(isolated.Services, manager.UserId,
            [PlatformPermissions.Accounts.Read, PlatformPermissions.Operators.Manage], Ct);
        await PlatformOperators.GrantAsync(isolated.Services, already.UserId,
            [PlatformPermissions.Operators.Manage, PlatformPermissions.Forms.ManageTemplates], Ct);
        await PlatformOperators.GrantAsync(isolated.Services, reader.UserId, [PlatformPermissions.Accounts.Read], Ct);

        await using var admin = AdminContext(isolated);
        var migrator = admin.GetService<IMigrator>();
        await migrator.MigrateAsync(before, Ct);
        await migrator.MigrateAsync(upgrade, Ct);
        await migrator.MigrateAsync(before, Ct);
        await migrator.MigrateAsync(upgrade, Ct);

        var operators = new[] { manager.UserId, already.UserId, reader.UserId };
        var assignments = await admin.PlatformPermissionAssignments.AsNoTracking()
            .Where(row => operators.Contains(row.UserId)).ToDictionaryAsync(row => row.UserId, Ct);
        Assert.Equal([PlatformPermissions.Accounts.Read, PlatformPermissions.Operators.Manage, PlatformPermissions.Forms.ManageTemplates],
            assignments[manager.UserId].Permissions);
        Assert.Equal([PlatformPermissions.Operators.Manage, PlatformPermissions.Forms.ManageTemplates],
            assignments[already.UserId].Permissions);
        Assert.Equal([PlatformPermissions.Accounts.Read], assignments[reader.UserId].Permissions);
        var evidence = Assert.Single(await admin.SecurityEvents.AsNoTracking().Where(row => row.Reason == reason
            && row.TargetAccountId != null && operators.Contains(row.TargetAccountId.Value)).ToArrayAsync(Ct));
        Assert.Equal(manager.UserId, evidence.TargetAccountId);
        Assert.Equal(SecurityEventType.PlatformOperatorPermissionsChanged, evidence.Type);
        Assert.Equal(AuditActorKind.System, evidence.ActorKind);
    }

    private static ApplicationDbContext AdminContext(ApiFactory isolated)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options, new TenantContext());
    }
}
