namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>Las organizaciones con archivos liberados a los que ya les toca otro rescate, y si Plataforma tiene alguno.</summary>
public sealed record ReleasedFileOwnersRow(IReadOnlyList<Guid> OrganizationIds, bool PlatformDue);
