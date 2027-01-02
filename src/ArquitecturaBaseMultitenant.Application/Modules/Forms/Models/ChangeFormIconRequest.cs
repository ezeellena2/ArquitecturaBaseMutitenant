namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Edición del emoji con la versión y el valor que se mostraron antes de confirmar.</summary>
public sealed record ChangeFormIconRequest(Guid Id, string? Icon, string? ExpectedIcon, uint Version);
