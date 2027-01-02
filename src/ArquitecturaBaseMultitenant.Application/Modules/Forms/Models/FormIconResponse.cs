namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Emoji y versión efectiva del recurso al confirmar el cambio.</summary>
public sealed record FormIconResponse(Guid Id, string? Icon, uint Version);
