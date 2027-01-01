using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>Una consulta al número de Plataforma (ADR 0038, precisión del 03/10): sin bandejas, la atienden los operadores.</summary>
public sealed class PlatformWhatsAppChat : WhatsAppChatBase, IGrowsWithoutBound
{
    private PlatformWhatsAppChat() { }

    /// <summary>
    /// El destino privado ya atiende esta entrada. Meta solo informa segundos, mientras que el saludo del bot
    /// conserva fracciones. En el mismo segundo se muestra el aviso, sin extender la ventana ni mover el reloj.
    /// </summary>
    public void RecordServiceRequest(DateTime occurredAtUtc, string notice)
    {
        RecordInbound(occurredAtUtc, notice, answeredFromPhone: true);
        if (occurredAtUtc < LastMessageAtUtc && occurredAtUtc.Ticks / TimeSpan.TicksPerSecond == LastMessageAtUtc.Ticks / TimeSpan.TicksPerSecond)
            RecordNotice(LastMessageAtUtc, notice);
    }

    public static PlatformWhatsAppChat Create(Guid channelId, PhoneNumber waId, DateTime nowUtc)
    {
        var chat = new PlatformWhatsAppChat();
        chat.Initialize(channelId, waId, nowUtc);
        return chat;
    }
}
