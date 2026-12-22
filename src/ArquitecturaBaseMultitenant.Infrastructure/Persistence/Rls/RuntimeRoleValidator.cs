using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;

/// <summary>Falla al arrancar si la conexión operativa puede saltear RLS, usa otra collation o carece de los esquemas de fondo.</summary>
public static class RuntimeRoleValidator
{
    // Al retirar Wolverine, messaging conserva las funciones de RabbitMQ aunque ya no tenga tablas.
    private const string MissingRoutingGrants = """
        EXISTS (
            SELECT 1 FROM (VALUES
                ('messaging.route_files(uuid[],uuid,interval)'),
                ('messaging.can_rescue_file(uuid,uuid)'),
                ('messaging.route_message(text,text,uuid,bytea,interval)'),
                ('messaging.hold_turn(text,text,uuid,integer,uuid,text,interval,interval)'),
                ('messaging.has_work_signal(text,uuid)')
            ) AS required(signature)
            WHERE has_function_privilege(to_regprocedure(required.signature), 'EXECUTE') IS NOT TRUE)
        """;

    private static readonly string[] RequiredBackgroundSchemas =
    [
        Scheduling.HangfireSchemaInstaller.SchemaName,
        Queues.QueuesRegistration.SchemaName,
    ];

    public static async Task ValidateAsync(string connectionString, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        await using var connection = DatabaseConnections.ForRoleValidation(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"""
            SELECT r.rolname, r.rolsuper, r.rolbypassrls, r.rolcreatedb, r.rolcreaterole,
                   d.datdba = r.oid, d.datlocprovider::text, d.datlocale,
                   pg_has_role(current_user, 'mt_owner', 'MEMBER'),
                   EXISTS (SELECT 1 FROM pg_roles granted
                           WHERE granted.oid <> r.oid
                             AND (granted.rolsuper OR granted.rolbypassrls)
                             AND pg_has_role(r.oid, granted.oid, 'MEMBER')),
                   EXISTS (SELECT 1 FROM pg_namespace n
                           WHERE n.nspname IN ('platform', 'identity', 'tenant', 'public_site', 'engagement', 'hangfire', 'messaging')
                             AND has_schema_privilege(n.oid, 'CREATE')),
                   EXISTS (SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                           WHERE n.nspname IN ('platform', 'identity', 'tenant', 'public_site', 'engagement', 'hangfire', 'messaging')
                             AND c.relowner = r.oid),
                   EXISTS (SELECT 1
                           FROM unnest(@backgroundSchemas) AS s(name)
                           LEFT JOIN pg_namespace n ON n.nspname = s.name
                           WHERE n.oid IS NULL
                              OR NOT has_schema_privilege(r.oid, n.oid, 'USAGE')
                              OR (NOT EXISTS (SELECT 1 FROM pg_class c
                                              WHERE c.relnamespace = n.oid AND c.relkind IN ('r', 'p'))
                                  AND (s.name <> 'messaging' OR {MissingRoutingGrants}))
                              OR EXISTS (
                                  SELECT 1 FROM pg_class c
                                  WHERE c.relnamespace = n.oid AND c.relkind IN ('r', 'p')
                                    AND (NOT has_table_privilege(r.oid, c.oid, 'SELECT')
                                      OR NOT has_table_privilege(r.oid, c.oid, 'INSERT')
                                      OR NOT has_table_privilege(r.oid, c.oid, 'UPDATE')
                                      OR NOT has_table_privilege(r.oid, c.oid, 'DELETE')))
                              OR EXISTS (
                                  SELECT 1 FROM pg_class c
                                  WHERE c.relnamespace = n.oid AND c.relkind = 'S'
                                    AND (NOT has_sequence_privilege(r.oid, c.oid, 'USAGE')
                                      OR NOT has_sequence_privilege(r.oid, c.oid, 'SELECT')
                                      OR NOT has_sequence_privilege(r.oid, c.oid, 'UPDATE'))))
            FROM pg_roles r CROSS JOIN pg_database d
            WHERE r.rolname = current_user AND d.datname = current_database()
            """, connection);
        command.Parameters.AddWithValue("backgroundSchemas", RequiredBackgroundSchemas);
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
            OwnsApplicationRelation: reader.GetBoolean(11),
            MissingBackgroundSchemaGrants: reader.GetBoolean(12));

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
        bool OwnsApplicationRelation,
        bool MissingBackgroundSchemaGrants = false);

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
        if (inspection.MissingBackgroundSchemaGrants) violations.Add("background_schema_grants");

        return violations;
    }
}
