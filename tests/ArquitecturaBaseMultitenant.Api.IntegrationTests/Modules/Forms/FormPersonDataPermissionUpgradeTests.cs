using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// El Dueño de cada organización existente recibe <c>formpersondata.manage</c> una sola vez, y nadie más (E16, B2);
/// la caché de los roles de esa organización avanza su generación una vez, solo cuando cambia (cache.md §5).
/// </summary>
public sealed class FormPersonDataPermissionUpgradeTests
{
    private const string Upgrade = "20261206153533_SystemRoleFormPersonDataPermissions";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Existing_owners_receive_person_data_permission_once_and_other_roles_do_not()
    {
        await using var factory = ApiFactory.ForMigrationBeforeBankEntities();
        await factory.InitializeAsync();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantMissing = await OrganizationJourney.StageAsync(factory, owner, "Datos de las personas upgrade", Ct);
        var tenantAlreadyHad = await OrganizationJourney.StageAsync(factory, owner, "Datos de las personas ya presente", Ct);

        await SqlAsync(factory, tenantMissing, """
            UPDATE tenant."Roles" SET "Permissions" = array_remove("Permissions", 'formpersondata.manage')
            WHERE "IsSystemRole";
            """);

        var beforeMissing = await RolesAsync(factory, tenantMissing);
        var generationMissingBefore = await RolesGenerationAsync(factory, tenantMissing);
        var beforeAlready = await RolesAsync(factory, tenantAlreadyHad);
        var generationAlreadyBefore = await RolesGenerationAsync(factory, tenantAlreadyHad);

        await using var db = AdminContext(factory);
        var migrator = db.GetService<IMigrator>();
        var previous = Previous(db);
        await migrator.MigrateAsync(previous, Ct);
        await migrator.MigrateAsync(Upgrade, Ct);
        await migrator.MigrateAsync(previous, Ct);
        await migrator.MigrateAsync(Upgrade, Ct);
        await migrator.MigrateAsync(cancellationToken: Ct);

        var afterMissing = await RolesAsync(factory, tenantMissing);
        Assert.Equal(beforeMissing.Length, afterMissing.Length);
        foreach (var role in afterMissing)
        {
            var old = beforeMissing.Single(value => value.Id == role.Id);
            var expected = role.Name == SystemRoles.TenantAdmin && role.IsSystemRole
                ? old.Permissions.Append(Permissions.Forms.PersonDataManage)
                : old.Permissions;
            Assert.Equal(expected, role.Permissions);
        }

        Assert.Equal(
            1,
            afterMissing.Single(role => role.Name == SystemRoles.TenantAdmin)
                .Permissions.Count(permission => permission == Permissions.Forms.PersonDataManage));
        Assert.DoesNotContain(
            Permissions.Forms.PersonDataManage,
            afterMissing.Single(role => role.Name == SystemRoles.CompanyAdmin).Permissions);
        Assert.Equal(generationMissingBefore + 1, await RolesGenerationAsync(factory, tenantMissing));

        // Una organización que ya tenía el permiso no lo duplica ni avanza su generación de caché.
        var afterAlready = await RolesAsync(factory, tenantAlreadyHad);
        foreach (var role in afterAlready)
        {
            var old = beforeAlready.Single(value => value.Id == role.Id);
            Assert.Equal(old.Permissions, role.Permissions);
        }

        Assert.Equal(generationAlreadyBefore, await RolesGenerationAsync(factory, tenantAlreadyHad));
    }

    private static async Task<long> RolesGenerationAsync(ApiFactory factory, Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tag = CacheTags.Roles(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().CacheTagVersions.AsNoTracking()
            .Where(version => version.Tag == tag).Select(version => version.Generation).SingleOrDefaultAsync(Ct);
    }

    private static ApplicationDbContext AdminContext(ApiFactory factory)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options, new TenantContext());
    }

    private static string Previous(ApplicationDbContext db)
    {
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.IndexOf(migrations, Upgrade);
        Assert.True(index > 0);
        return migrations[index - 1];
    }

    private static async Task SqlAsync(ApiFactory factory, Guid tenantId, string sql)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<RoleRow[]> RolesAsync(ApiFactory factory, Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var roles = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Roles.AsNoTracking()
            .OrderBy(role => role.Name)
            .ToArrayAsync(Ct);
        return roles.Select(role => new RoleRow(role.Id, role.Name, role.IsSystemRole, [.. role.Permissions])).ToArray();
    }

    private sealed record RoleRow(Guid Id, string Name, bool IsSystemRole, string[] Permissions);
}
