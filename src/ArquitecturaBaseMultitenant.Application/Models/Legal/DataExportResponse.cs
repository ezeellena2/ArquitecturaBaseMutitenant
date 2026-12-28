namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Acuse del pedido, sin datos del usuario ni del archivo.</summary>
public sealed record DataExportResponse(Guid Id, string State, DateTime RequestedAtUtc);
