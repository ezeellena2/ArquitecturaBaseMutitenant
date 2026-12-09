namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Editar el máximo por archivo con la versión leída.</summary>
public sealed record UpdateFormSettingsHttpRequest(int? MaxFileMiB, uint? Version);
