namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>
/// El cupo diario de consultas, con la clave de la plataforma o con la propia: entra una consulta más mientras lo reservado y lo
/// consumido no llegan al límite. La misma regla admite un turno y mira una subida antes de leerla (ADR 0064 §2).
/// </summary>
public static class AssistantDailyQuotaRule
{
    public static bool CanReserve(int reservedQueries, int consumedQueries, int limit) => (long)reservedQueries + consumedQueries < limit;

    /// <summary>
    /// Hasta cuándo cuenta la fila de un día. Con otra zona horaria la misma fecha termina a otra hora: vale la más tarde, así
    /// cambiar de zona nunca devuelve antes lo que ya se usó.
    /// </summary>
    public static DateTime KeepUntil(DateTime? currentUtc, DateTime endUtc)
    {
        if (endUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(endUtc));
        return currentUtc is { } current && current > endUtc ? current : endUtc;
    }
}
