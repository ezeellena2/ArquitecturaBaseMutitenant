using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;

/// <summary>Falla al arrancar si la conexión operativa puede saltear RLS o usa otra collation.</summary>
public static class RuntimeRoleValidator
{
    public static async Task ValidateAsync(string connectionString, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT r.rolname, r.rolsuper, r.rolbypassrls, r.rolcreatedb, r.rolcreaterole,
                   d.datdba = r.oid, d.datlocprovider::text, d.datlocale,
                   pg_has_role(current_user, 'mt_owner', 'MEMBER'),
                   EXISTS (SELECT 1 FROM pg_roles granted
                           WHERE granted.oid <> r.oid
                             AND (granted.rolsuper OR granted.rolbypassrls)
                             AND pg_has_role(r.oid, granted.oid, 'MEMBER')),
                   EXISTS (SELECT 1 FROM pg_namespace n
                           WHERE n.nspname IN ('platform', 'identity', 'tenant', 'public_site', 'engagement')
                             AND has_schema_privilege(n.oid, 'CREATE')),
                   EXISTS (SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                           WHERE n.nspname IN ('platform', 'identity', 'tenant', 'public_site', 'engagement')
                             AND c.relowner = r.oid)
            FROM pg_roles r CROSS JOIN pg_database d
            WHERE r.rolname = current_user AND d.datname = current_database()
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException("The runtime database role or database was not found.");
        }

        var inspection = new RoleInspection(
            RoleName: reader.GetString(0),
            IsSuperuser: reader.GetBoolean(1),
            CanBypassRls: reader.GetBoolean(2),
            CanCreateDb: reader.GetBoolean(3),
            CanCreateRole: reader.GetBoolean(4),
            IsDatabaseOwner: reader.GetBoolean(5),
            LocaleProvider: reader.GetString(6),
            Locale: reader.IsDBNull(7) ? null : reader.GetString(7),
            IsOwnerMember: reader.GetBoolean(8),
            IsPrivilegedRoleMember: reader.GetBoolean(9),
            HasSchemaCreate: reader.GetBoolean(10),
            OwnsApplicationRelation: reader.GetBoolean(11));

        var violations = FindViolations(inspection);
        if (violations.Count > 0)
        {
            throw new InvalidOperationException(
                "The runtime role must be unprivileged and the database must use ICU es-AR. Violations: "
                + string.Join(", ", violations) + ".");
        }
    }

    internal readonly record struct RoleInspection(
        string RoleName,
        bool IsSuperuser,
        bool CanBypassRls,
        bool CanCreateDb,
        bool CanCreateRole,
        bool IsDatabaseOwner,
        string LocaleProvider,
        string? Locale,
        bool IsOwnerMember,
        bool IsPrivilegedRoleMember,
        bool HasSchemaCreate,
        bool OwnsApplicationRelation);

    internal static IReadOnlyList<string> FindViolations(RoleInspection inspection)
    {
        var violations = new List<string>();

        if (inspection.RoleName != "mt_app") violations.Add("role_name");
        if (inspection.IsSuperuser) violations.Add("superuser");
        if (inspection.CanBypassRls) violations.Add("bypassrls");
        if (inspection.CanCreateDb) violations.Add("createdb");
        if (inspection.CanCreateRole) violations.Add("createrole");
        if (inspection.IsDatabaseOwner) violations.Add("database_owner");
        if (inspection.LocaleProvider != "i") violations.Add("locale_provider");
        if (!string.Equals(inspection.Locale, DatabaseBootstrapExtensions.DatabaseIcuLocale, StringComparison.OrdinalIgnoreCase))
            violations.Add("icu_locale");
        if (inspection.IsOwnerMember) violations.Add("owner_membership");
        if (inspection.IsPrivilegedRoleMember) violations.Add("privileged_role_membership");
        if (inspection.HasSchemaCreate) violations.Add("schema_create");
        if (inspection.OwnsApplicationRelation) violations.Add("relation_owner");

        return violations;
    }
}
