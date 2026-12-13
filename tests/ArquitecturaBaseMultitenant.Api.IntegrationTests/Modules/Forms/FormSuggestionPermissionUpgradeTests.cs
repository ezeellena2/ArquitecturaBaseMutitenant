using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed class FormSuggestionPermissionUpgradeTests
{
    private const string Upgrade = "20261212142401_SystemRoleFormSuggestionPermissions";
    private const string Grant = Permissions.Forms.SuggestionsManage;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Owners_receive_one_grant_through_RLS_and_only_changed_organizations_advance_their_roles_generation()
    {
        await using var factory = ApiFactory.ForMigrationBeforeBankEntities(backgroundJobs: false);
        await factory.InitializeAsync();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var existing = await OrganizationJourney.StageAsync(factory, owner, "Roles existentes", Ct);
        var current = await OrganizationJourney.StageAsync(factory, owner, "Roles actuales", Ct);
        await CreateCustomRoleAsync(factory, existing);

        await using (var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, existing, Ct))
        await using (var clear = new NpgsqlCommand("""
            UPDATE tenant."Roles" SET "Permissions" = array_remove("Permissions", @permission)
            WHERE "Name" = 'TenantAdmin' AND "IsSystemRole"
            """, connection))
        {
            clear.Parameters.AddWithValue("permission", Grant);
            Assert.Equal(1, await clear.ExecuteNonQueryAsync(Ct));
        }

        var rolesBefore = await ReadRolesAsync(factory, existing);
        var currentBefore = await ReadRolesAsync(factory, current);
        var generationBefore = await RolesGenerationAsync(factory, existing);
        var currentGeneration = await RolesGenerationAsync(factory, current);
        Assert.DoesNotContain(Grant, rolesBefore.Single(role => role.Name == SystemRoles.TenantAdmin).Permissions);
        Assert.Contains(Grant, currentBefore.Single(role => role.Name == SystemRoles.TenantAdmin).Permissions);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var previous = db.Database.GetMigrations().TakeWhile(id => id != Upgrade).Last();
        await migrator.MigrateAsync(previous, Ct);
        await migrator.MigrateAsync(Upgrade, Ct);
        await migrator.MigrateAsync(previous, Ct);
        await migrator.MigrateAsync(Upgrade, Ct);

        AssertRoles(rolesBefore, await ReadRolesAsync(factory, existing), shouldAdd: true);
        AssertRoles(currentBefore, await ReadRolesAsync(factory, current), shouldAdd: false);
        Assert.Equal(generationBefore + 1, await RolesGenerationAsync(factory, existing));
        Assert.Equal(currentGeneration, await RolesGenerationAsync(factory, current));

        await using var outside = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId: null, Ct);
        await using var cannotRead = new NpgsqlCommand("""SELECT count(*) FROM tenant."Roles" """, outside);
        Assert.Equal(0L, await cannotRead.ExecuteScalarAsync(Ct));
    }

    private static void AssertRoles(Role[] before, Role[] after, bool shouldAdd)
    {
        Assert.Equal(before.Select(role => role.Id), after.Select(role => role.Id));
        foreach (var role in after)
        {
            var old = before.Single(expected => expected.Id == role.Id);
            Assert.Equal(old.TenantId, role.TenantId);
            Assert.Equal(shouldAdd && role.Name == SystemRoles.TenantAdmin ? old.Permissions.Append(Grant) : old.Permissions,
                role.Permissions);
        }
    }

    private static async Task<Role[]> ReadRolesAsync(ApiFactory factory, Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Roles.AsNoTracking()
            .OrderBy(role => role.Id).ToArrayAsync(Ct);
    }

    private static async Task<long> RolesGenerationAsync(ApiFactory factory, Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tag = CacheTags.Roles(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().CacheTagVersions.AsNoTracking()
            .Where(version => version.Tag == tag).Select(version => version.Generation).SingleOrDefaultAsync(Ct);
    }

    private static async Task CreateCustomRoleAsync(ApiFactory factory, Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var role = Role.Create("Edición de formularios", null, RoleScope.Organization, null, [Permissions.Forms.Manage]);
        Assert.True(role.IsSuccess);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            scope.ServiceProvider.GetRequiredService<IRoleRepository>().Add(role.Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }
}
