using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Deja que la aplicación de hoy guarde sobre un esquema anterior al canal de la auditoría, para las pruebas que preparan datos con una
/// migración vieja aplicada. Al soltarlo, el esquema vuelve a quedar como lo dejó esa migración y puede seguir subiendo o bajando.
/// </summary>
internal sealed class AuditChannelOnOldSchema : IAsyncDisposable
{
    private readonly string _adminConnection;

    private AuditChannelOnOldSchema(string adminConnection) => _adminConnection = adminConnection;

    internal static async Task<AuditChannelOnOldSchema> AddAsync(ApiFactory factory, CancellationToken ct)
    {
        await RunAsync(factory.AdminConnectionString, """ALTER TABLE tenant."AuditEntries" ADD COLUMN "Channel" character varying(60)""", ct);
        return new(factory.AdminConnectionString);
    }

    public async ValueTask DisposeAsync() =>
        await RunAsync(_adminConnection, """ALTER TABLE tenant."AuditEntries" DROP COLUMN "Channel" """, CancellationToken.None);

    private static async Task RunAsync(string connectionString, string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
