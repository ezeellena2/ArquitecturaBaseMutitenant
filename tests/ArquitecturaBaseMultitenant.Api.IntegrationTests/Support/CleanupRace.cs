using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Corre una limpieza una vez en el medio de lo que otra operación hace con las filas de una cuenta en la tabla armada: después de que
/// las lee para borrarlas, o justo antes de que las borre por condición, lo que haga primero. La limpieza filtra por fecha, sin la
/// cuenta, así que no se arma a sí misma.
/// </summary>
internal sealed class CleanupRace : DbCommandInterceptor
{
    private string _table = string.Empty;
    private Guid _userId;
    private Func<Task>? _during;

    public void Arm(string table, Guid userId, Func<Task> during)
    {
        _table = $"\"{table}\"";
        _userId = userId;
        _during = during;
    }

    public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        DbDataReader result, CancellationToken cancellationToken = default)
    {
        if (command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) && IsDeletion(command))
            await RunOnceAsync();
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (IsDeletion(command)) await RunOnceAsync();
        return result;
    }

    private async Task RunOnceAsync()
    {
        if (Interlocked.Exchange(ref _during, null) is { } during) await during();
    }

    // OpenIddict guarda la cuenta como texto.
    private bool IsDeletion(DbCommand command) => _during is not null
        && command.CommandText.Contains(_table, StringComparison.Ordinal)
        && command.Parameters.Cast<DbParameter>().Any(parameter => parameter.Value is Guid id && id == _userId
            || parameter.Value is string subject && subject == _userId.ToString("D"));
}
