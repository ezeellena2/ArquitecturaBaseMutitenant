using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Las migraciones del historial de catálogos (decisión 320) se niegan a bajar mientras guardan altas o marcas de uso. Una prueba
/// de una migración anterior que necesita volver atrás vacía ese historial como dueño en su base aislada: TRUNCATE no dispara el
/// trigger por fila que impide borrarlo, y la API nunca puede hacerlo.
/// </summary>
internal static class CatalogHistoryRollback
{
    public static async Task ForgetAsync(string adminConnectionString, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            """TRUNCATE tenant."FormCatalogHistoryKeys", tenant."FormCatalogUses";""", connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
