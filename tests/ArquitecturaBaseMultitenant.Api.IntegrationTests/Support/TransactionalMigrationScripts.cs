using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

internal static class TransactionalMigrationScripts
{
    /// <summary>Aplica un tramo transaccional de EF y su registro de historial sobre la base aislada.</summary>
    internal static async Task ApplyAsync(IMigrator migrator, string adminConnectionString, string from, string to,
        CancellationToken ct)
    {
        var script = migrator.GenerateScript(from, to, MigrationsSqlGenerationOptions.NoTransactions);
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var command = new NpgsqlCommand(script, connection, transaction);
        await command.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
