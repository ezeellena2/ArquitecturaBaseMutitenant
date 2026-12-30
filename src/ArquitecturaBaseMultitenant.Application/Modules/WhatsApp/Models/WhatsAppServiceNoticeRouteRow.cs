namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Datos transitorios del emisor y la ventana del destinatario. No se guardan en el sobre.</summary>
internal sealed record WhatsAppServiceNoticeRouteRow(Guid UserId, string? PhoneNumberId, string? VerifiedPhone,
    Guid? VerifiedPhoneMethodId, DateTime? LastInboundAtUtc, bool TemplateAvailable, string Language, Uri PublicOrigin)
{
    public override string ToString() => nameof(WhatsAppServiceNoticeRouteRow);
}
