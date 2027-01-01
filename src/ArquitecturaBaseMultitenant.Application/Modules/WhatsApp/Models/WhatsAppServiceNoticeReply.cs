namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Referencia al recibo citado. El sobre nunca lleva texto, teléfono ni enlace.</summary>
public sealed record WhatsAppServiceNoticeReply(Guid OutboxMessageId, Guid UserId, Guid PhoneMethodId, Guid ChannelId)
{
    public const string Channel = "helpdesk.notice";
    public const string ReplyChannel = "whatsapp.notice-reply";
    private const string Prefix = "notice:";

    internal static string Mark(Guid id) => $"{Prefix}{id:N}";

    internal static bool TryRead(string? value, out Guid id)
    {
        id = default;
        return value is not null && value.StartsWith(Prefix, StringComparison.Ordinal)
            && Guid.TryParseExact(value.AsSpan(Prefix.Length), "N", out id) && id != Guid.Empty;
    }

    public override string ToString() => nameof(WhatsAppServiceNoticeReply);
}
