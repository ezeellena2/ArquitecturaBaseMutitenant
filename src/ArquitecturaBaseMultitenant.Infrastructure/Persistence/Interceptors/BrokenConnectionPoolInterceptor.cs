using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Una conexión que se cae y vuelve (KAN-729). Npgsql no revisa las conexiones quietas del pool antes de prestarlas: después
/// de un corte de red o de un reinicio de la base, cada una le costaba un pedido fallido a una persona. Cuando abrir, un
/// comando o un commit fallan por la red (no por un error que devolvió PostgreSQL), se vacían los pools de la copia (app,
/// caché, salud: un corte los alcanza a todos): las quietas se cierran ya y las prestadas, al devolverse. Las siguientes se
/// abren de nuevo; a lo sumo, cada copia reabre sus conexiones una vez por corte.
/// </summary>
internal sealed partial class BrokenConnectionPoolInterceptor(ILogger<BrokenConnectionPoolInterceptor> logger)
    : IDbConnectionInterceptor, IDbCommandInterceptor, IDbTransactionInterceptor
{
    public void ConnectionFailed(DbConnection connection, ConnectionErrorEventData eventData) =>
        ClearIfNetworkFailure(connection, eventData.Exception);

    public Task ConnectionFailedAsync(DbConnection connection, ConnectionErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        ClearIfNetworkFailure(connection, eventData.Exception);
        return Task.CompletedTask;
    }

    public void CommandFailed(DbCommand command, CommandErrorEventData eventData) =>
        ClearIfNetworkFailure(command.Connection, eventData.Exception);

    public Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        ClearIfNetworkFailure(command.Connection, eventData.Exception);
        return Task.CompletedTask;
    }

    public void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) =>
        ClearIfNetworkFailure(eventData.Context?.Database.GetDbConnection(), eventData.Exception);

    public Task TransactionFailedAsync(DbTransaction transaction, TransactionErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        ClearIfNetworkFailure(eventData.Context?.Database.GetDbConnection(), eventData.Exception);
        return Task.CompletedTask;
    }

    private void ClearIfNetworkFailure(DbConnection? connection, Exception exception)
    {
        if (connection is not NpgsqlConnection || !IsNetworkFailure(exception)) return;
        NpgsqlConnection.ClearAllPools();
        LogPoolCleared(logger, exception.GetType().Name);
    }

    /// <summary>
    /// Una falla pasajera de Npgsql que no vino de PostgreSQL: el socket se cortó. Un <see cref="PostgresException"/>
    /// pasajero (un deadlock, una serialización) deja la conexión sana, y un comando que venció su plazo rompe solo la suya:
    /// con carga habría muchos y vaciar los pools en cada uno haría reabrir todas las conexiones a la vez.
    /// </summary>
    private static bool IsNetworkFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is NpgsqlException { IsTransient: true, InnerException: not TimeoutException } and not PostgresException)
                return true;
        }

        return false;
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "A database connection broke with {ExceptionType}; the pools were cleared so idle connections reopen")]
    private static partial void LogPoolCleared(ILogger logger, string exceptionType);
}
