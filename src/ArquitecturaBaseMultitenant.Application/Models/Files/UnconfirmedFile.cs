namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>El diario técnico agrupa por organización. Un dueño nulo representa Plataforma.</summary>
public sealed record UnconfirmedFile(string StorageKey, Guid? OrganizationId);
