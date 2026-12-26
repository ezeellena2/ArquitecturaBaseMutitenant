namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// Lo usado del cupo en un día, y hasta cuándo cuenta: el fin de ese día en la zona con la que se contó. Null en una fila que solo
/// escribió la versión anterior: cuenta en su fecha y en ninguna otra. No anticipa la admisión de otro turno.
/// </summary>
public sealed record AssistantDailyQuotaUsageRow(DateOnly Day, int ConsumedQueries, int ReservedQueries, DateTime? ExpiresAtUtc);
