using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// La configuración de WhatsApp de una organización (decisión 272): cuánto se guardan los mensajes de sus chats, de 1 al
/// máximo que fija la plataforma. Privada de la organización; sin fila vale el valor por defecto.
/// </summary>
public sealed class WhatsAppOrganizationSettings : Entity, ITenantOwned, IAuditable, IVersioned
{
    private WhatsAppOrganizationSettings() { }

    public Guid TenantId { get; private set; }
    public int ChatRetentionDays { get; private set; } = WhatsAppSettingsLimits.DefaultChatRetentionDays;
    public int FlowSessionHours { get; private set; } = WhatsAppSettingsLimits.DefaultFlowSessionHours;
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public static WhatsAppOrganizationSettings Create() => new();

    /// <summary>
    /// Cambia el plazo de los chats y, cuando llega (<c>null</c> conserva lo guardado para convivir entre versiones, ADR 0060),
    /// el tiempo para contestar un formulario por WhatsApp; fuera de rango no cambia nada y responde el error de su campo.
    /// </summary>
    public Result Update(int chatRetentionDays, int maxChatRetentionDays, int? flowSessionHours = null,
        int maxFlowSessionHours = WhatsAppSettingsLimits.DefaultMaxFlowSessionHours)
    {
        if (chatRetentionDays < WhatsAppSettingsLimits.MinChatRetentionDays || chatRetentionDays > maxChatRetentionDays)
            return WhatsAppErrors.ChatRetentionOutOfRange(maxChatRetentionDays);
        if (flowSessionHours is { } hours && (hours < WhatsAppSettingsLimits.MinFlowSessionHours || hours > maxFlowSessionHours))
            return WhatsAppErrors.FlowSessionHoursOutOfRange(maxFlowSessionHours);
        ChatRetentionDays = chatRetentionDays;
        if (flowSessionHours is { } validHours) FlowSessionHours = validHours;
        return Result.Success();
    }
}
