namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Balance de una pasada de costos. Pendiente es una reserva que sigue retenida porque su costo todavía no se pudo leer.</summary>
public sealed record HelpdeskClassificationSettlementResult(int Failures, bool OutOfTime, bool Pending);
