namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Datos transitorios del emisor y la ventana del destinatario. No se guardan en el sobre.</summary>
public sealed record WhatsAppServiceNoticeRouteRow(Guid UserId, string? PhoneNumberId, string? VerifiedPhone,
    Guid? VerifiedPhoneMethodId, DateTime? LastInboundAtUtc, bool TemplateAvailable, string Language, Uri? PublicOrigin,
    Guid? ChannelId = null, string TemplateName = "soporte_novedad")
{
    public DateTime? WindowEnd(DateTime nowUtc) =>
        LastInboundAtUtc is { Kind: DateTimeKind.Utc } inbound && inbound <= nowUtc &&
        inbound + Domain.WhatsApp.WhatsAppChatBase.Window > nowUtc ? inbound + Domain.WhatsApp.WhatsAppChatBase.Window : null;

    internal static string? Link(Uri? origin, string path) =>
        origin?.Scheme == Uri.UriSchemeHttps && path.StartsWith('/') && Uri.TryCreate(origin, path, out var link)
        && link.Authority == origin.Authority && link.Scheme == Uri.UriSchemeHttps && link.UserInfo.Length == 0
            ? link.AbsoluteUri : null;

    public override string ToString() => nameof(WhatsAppServiceNoticeRouteRow);
}
