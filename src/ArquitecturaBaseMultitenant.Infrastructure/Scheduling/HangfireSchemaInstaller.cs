using Hangfire.PostgreSql;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Instala o actualiza el esquema <c>hangfire</c> con <c>mt_owner</c> y otorga a <c>mt_app</c> únicamente permisos DML
/// explícitos tabla por tabla y secuencia por secuencia, sin privilegios por defecto en <c>pg_default_acl</c> (ADR 0076 §2).
/// Se ejecuta en el arranque de Development, en los tests y en el paso de migraciones del despliegue (E10).
/// </summary>
public static class HangfireSchemaInstaller
{
    public const string SchemaName = "hangfire";

    public static async Task InstallAsync(string adminConnectionString, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(adminConnectionString);

        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(cancellationToken);

        await using (var roleCheck = new NpgsqlCommand("SELECT current_user", connection))
        {
            var currentUser = (string?)await roleCheck.ExecuteScalarAsync(cancellationToken);
            if (!string.Equals(currentUser, "mt_owner", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"HangfireSchemaInstaller must run as 'mt_owner', but connected as '{currentUser}'.");
            }
        }

        PostgreSqlObjectsInstaller.Install(connection, SchemaName);

        await ExecuteAsync(connection, """
            REVOKE ALL PRIVILEGES ON SCHEMA hangfire FROM PUBLIC;
            REVOKE ALL PRIVILEGES ON SCHEMA hangfire FROM mt_app;
            GRANT USAGE ON SCHEMA hangfire TO mt_app;
            """, cancellationToken);

        var quotedTables = await ReadQuotedRelationsAsync(connection, "r", "p", cancellationToken);
        foreach (var table in quotedTables)
        {
            await ExecuteAsync(
                connection,
                $"REVOKE ALL PRIVILEGES ON TABLE hangfire.{table} FROM mt_app; GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE hangfire.{table} TO mt_app;",
                cancellationToken);
        }

        var quotedSequences = await ReadQuotedRelationsAsync(connection, "S", null, cancellationToken);
        foreach (var sequence in quotedSequences)
        {
            await ExecuteAsync(
                connection,
                $"REVOKE ALL PRIVILEGES ON SEQUENCE hangfire.{sequence} FROM mt_app; GRANT USAGE, SELECT, UPDATE ON SEQUENCE hangfire.{sequence} TO mt_app;",
                cancellationToken);
        }
    }

    private static async Task<List<string>> ReadQuotedRelationsAsync(
        NpgsqlConnection connection,
        string firstKind,
        string? secondKind,
        CancellationToken cancellationToken)
    {
        var kinds = secondKind is null ? new[] { firstKind } : new[] { firstKind, secondKind };
        await using var command = new NpgsqlCommand("""
            SELECT quote_ident(c.relname)
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = @schema AND c.relkind::text = ANY(@kinds)
            ORDER BY c.relname
            """, connection);
        command.Parameters.AddWithValue("schema", SchemaName);
        command.Parameters.AddWithValue("kinds", kinds);

        var relations = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            relations.Add(reader.GetString(0));
        }

        return relations;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
