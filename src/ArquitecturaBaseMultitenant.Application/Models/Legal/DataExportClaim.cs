namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Identifica el pedido de la cuenta. La publicación vuelve a comprobar su estado bajo bloqueo.</summary>
public sealed record DataExportClaim(Guid ExportId, Guid UserId, DateTime RequestedAtUtc);
