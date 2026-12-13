namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Las organizaciones con archivos del chat vencidos sin bajar, y si Plataforma tiene alguno (ADR 0080 §4).</summary>
public sealed record WhatsAppDueChatMediaTargetsRow(IReadOnlyList<Guid> OrganizationIds, bool PlatformDue);
