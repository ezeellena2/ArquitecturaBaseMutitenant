namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Los plazos de la configuración de WhatsApp (decisiones 270 y 272): cuánto se guardan los chats de la plataforma y de cada
/// organización, y el máximo que Plataforma les deja elegir. Sin valor guardado, valen los de defecto.
/// </summary>
public static class WhatsAppSettingsLimits
{
    public const int DefaultChatRetentionDays = 90;
    public const int MinChatRetentionDays = 1;
    public const int MaxChatRetentionDays = 3650;

    /// <summary>El máximo que una organización puede elegir para sus chats, si Plataforma no lo cambió.</summary>
    public const int DefaultMaxOrganizationChatRetentionDays = 3650;

    /// <summary>Tiempo para contestar un formulario por WhatsApp (E14, decisión 270): 24 h por defecto, de 1 a 168 h.</summary>
    public const int DefaultFlowSessionHours = 24;
    public const int MinFlowSessionHours = 1;
    public const int MaxFlowSessionHours = 168;

    /// <summary>El máximo que una organización puede elegir para contestar un formulario, si Plataforma no lo cambió.</summary>
    public const int DefaultMaxFlowSessionHours = 168;
}
