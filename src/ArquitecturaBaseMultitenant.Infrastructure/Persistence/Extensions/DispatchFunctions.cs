using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;

/// <summary>Filtra por el trabajo exacto antes de limitar el lote, dentro de la consulta de rescate.</summary>
internal static class DispatchFunctions
{
    [DbFunction("has_work_signal", Schema = "messaging")]
    public static bool HasWorkSignal(string family, Guid workId) => throw new NotSupportedException("Database query only.");
}
