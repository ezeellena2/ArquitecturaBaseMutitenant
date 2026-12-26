using System.Data.Common;

namespace ArquitecturaBaseMultitenant.Application.Common.Exceptions;

/// <summary>Reconoce que lo que falló fue la base y no quien la usa: el mismo pedido puede salir bien en un rato.</summary>
public static class DatabaseFailure
{
    /// <summary>El proveedor marca como pasajeras las fallas de red y de conexión, que EF envuelve.</summary>
    public static bool IsTransient(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
            if (current is DbException { IsTransient: true }) return true;
        return false;
    }
}
