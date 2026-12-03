namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>
/// La configuración de WhatsApp de la plataforma (B18 y E14, 270): los países que reciben códigos (al menos uno, de los habilitados y
/// sin repetir), cuánto se guardan sus chats, el máximo que puede elegir una organización para sus chats y para contestar un formulario.
/// </summary>
public sealed record PlatformWhatsAppSettingsResponse(IReadOnlyList<string> AllowedCountries, int ChatRetentionDays,
    int MaxOrganizationChatRetentionDays, uint Version, int MaxFlowSessionHours);

public sealed record UpdatePlatformWhatsAppSettingsRequest(IReadOnlyList<string>? AllowedCountries, int? ChatRetentionDays,
    int? MaxOrganizationChatRetentionDays, uint? Version, int? MaxFlowSessionHours = null);

/// <summary>
/// La configuración de WhatsApp de la organización (B18 y E14, 270): cuánto se guardan sus chats, el tiempo para contestar un formulario
/// y los máximos que fija la plataforma, que la pantalla nombra en la (i) y en el error.
/// </summary>
public sealed record WhatsAppOrganizationSettingsResponse(int ChatRetentionDays, int MaxOrganizationChatRetentionDays, uint Version,
    int FlowSessionHours, int MaxFlowSessionHours);

public sealed record UpdateWhatsAppOrganizationSettingsRequest(int? ChatRetentionDays, uint? Version, int? FlowSessionHours = null);
