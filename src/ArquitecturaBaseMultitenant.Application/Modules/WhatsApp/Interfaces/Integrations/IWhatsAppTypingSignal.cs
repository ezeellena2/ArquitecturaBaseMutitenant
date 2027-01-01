namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

/// <summary>Solo una lectura explícitamente autorizada del mensaje original admite el indicador transitorio.</summary>
internal interface IWhatsAppTypingSignal
{
    WhatsAppTypingPermission? Authorize(WhatsAppTypingTarget target);

    // Una sola emisión local sin esperas ni reintentos. Terminar la observación no cancela una señal ya enviada.
    IDisposable Start(WhatsAppTypingPermission permit);
}

internal sealed record WhatsAppTypingTarget(Guid TenantId, Guid ChannelId, Guid ChatId, Guid MessageId, string Wamid)
{
    public override string ToString() => nameof(WhatsAppTypingTarget);
}

internal sealed record WhatsAppTypingPermission(WhatsAppTypingTarget Target, CancellationToken Withdrawn);
