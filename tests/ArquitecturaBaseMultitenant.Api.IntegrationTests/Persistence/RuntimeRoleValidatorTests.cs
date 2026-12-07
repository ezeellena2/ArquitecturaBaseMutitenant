using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// Comprueba cada condición del rol de la aplicación por separado, sin base: una que falla se nombra sola, aunque las
/// demás pasen. La prueba contra la base real, que altera el rol, está en <see cref="BootstrapTests"/>.
/// </summary>
public sealed class RuntimeRoleValidatorTests
{
    [Fact]
    public void Find_violations_evaluates_each_privilege_and_collation_check_independently()
    {
        var valid = new RuntimeRoleValidator.RoleInspection(
            RoleName: "mt_app",
            IsSuperuser: false,
            CanBypassRls: false,
            CanCreateDb: false,
            CanCreateRole: false,
            IsDatabaseOwner: false,
            LocaleProvider: "i",
            Locale: DatabaseBootstrapExtensions.DatabaseIcuLocale,
            IsOwnerMember: false,
            IsPrivilegedRoleMember: false,
            HasSchemaCreate: false,
            OwnsApplicationRelation: false);

        Assert.Empty(RuntimeRoleValidator.FindViolations(valid));
        Assert.Equal(["role_name"], RuntimeRoleValidator.FindViolations(valid with { RoleName = "mt_owner" }));
        Assert.Equal(["superuser"], RuntimeRoleValidator.FindViolations(valid with { IsSuperuser = true }));
        Assert.Equal(["bypassrls"], RuntimeRoleValidator.FindViolations(valid with { CanBypassRls = true }));
        Assert.Equal(["createdb"], RuntimeRoleValidator.FindViolations(valid with { CanCreateDb = true }));
        Assert.Equal(["createrole"], RuntimeRoleValidator.FindViolations(valid with { CanCreateRole = true }));
        Assert.Equal(["database_owner"], RuntimeRoleValidator.FindViolations(valid with { IsDatabaseOwner = true }));
        Assert.Equal(["locale_provider"], RuntimeRoleValidator.FindViolations(valid with { LocaleProvider = "c" }));
        Assert.Equal(["icu_locale"], RuntimeRoleValidator.FindViolations(valid with { Locale = null }));
        Assert.Equal(["icu_locale"], RuntimeRoleValidator.FindViolations(valid with { Locale = "en-US" }));
        Assert.Equal(["owner_membership"], RuntimeRoleValidator.FindViolations(valid with { IsOwnerMember = true }));
        Assert.Equal(["privileged_role_membership"], RuntimeRoleValidator.FindViolations(valid with { IsPrivilegedRoleMember = true }));
        Assert.Equal(["schema_create"], RuntimeRoleValidator.FindViolations(valid with { HasSchemaCreate = true }));
        Assert.Equal(["relation_owner"], RuntimeRoleValidator.FindViolations(valid with { OwnsApplicationRelation = true }));
        Assert.Equal(["background_schema_grants"], RuntimeRoleValidator.FindViolations(valid with { MissingBackgroundSchemaGrants = true }));
    }
}
