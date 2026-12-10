namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>El tope guardado por la organización y el que aplica Plataforma.</summary>
public sealed record FormOrganizationSettingsResponse(int MaxFileMiB, int PlatformMaxFileMiB, uint Version);

/// <summary>El tope de archivo guardado en Plataforma.</summary>
public sealed record FormPlatformSettingsResponse(int MaxFileMiB, uint Version);

public sealed record UpdateFormSettingsRequest(int? MaxFileMiB, uint? Version);
