using System.Data.Common;

namespace ArquitecturaBaseMultitenant.Application.Common.Exceptions;

/// <summary>Reconoce que lo que falló fue la base y no quien la usa: el mismo pedido puede salir bien en un rato.</summary>
public static class DatabaseFailure
{
    // 40001 serialización, 40P01 interbloqueo, 55P03 bloqueo no disponible y 57014 consulta cancelada. La clase 23 son las restricciones.
    private static readonly HashSet<string> RolledBackStates = new(["40001", "40P01", "55P03", "57014"], StringComparer.Ordinal);
    private const string ConstraintClass = "23";

    /// <summary>El proveedor marca como pasajeras las fallas de red y de conexión, que EF envuelve.</summary>
    public static bool IsTransient(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
            if (current is DbException { IsTransient: true }) return true;
        return false;
    }

    /// <summary>
    /// Seguro que no quedó nada guardado: la base rechazó la transacción, o se canceló antes de pedirle el commit. Una conexión caída
    /// o un commit sin respuesta no alcanzan, porque pudo haber guardado igual.
    /// </summary>
    public static bool IsRolledBack(Exception exception) =>
        IsRejectedByDatabase(exception) || exception is OperationCanceledException and not CommitCanceledException;

    /// <summary>La base contestó que deshizo la transacción, también si lo dijo al confirmar.</summary>
    public static bool IsRejectedByDatabase(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
            if (current is ConcurrencyConflictException or UniqueConstraintViolationException or ForeignKeyViolationException
                || (current is DbException { SqlState: { } state }
                    && (state.StartsWith(ConstraintClass, StringComparison.Ordinal) || RolledBackStates.Contains(state)))) return true;
        return false;
    }
}
