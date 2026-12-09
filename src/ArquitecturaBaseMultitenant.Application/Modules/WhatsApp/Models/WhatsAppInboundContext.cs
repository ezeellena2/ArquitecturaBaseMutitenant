using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
/// <summary>
/// Propiedad original revalidada bajo Phone, cuenta, contacto y mensaje. Nunca representa al dueño posterior.
/// OriginalMethodOwned: el teléfono sigue siendo verificado de esa cuenta; OriginalMethodAvailable, además, sirve para entrar.
/// OriginalMethodVerifiedAtUtc: desde cuándo esa cuenta tiene verificado el teléfono, solo si sigue siendo suyo (KAN-13).
/// </summary>
public sealed record WhatsAppInboundContext(WhatsAppMessage Message, WhatsAppContact? Contact,
    UserAccountRow? OriginalAccount, LoginMethod? OriginalMethod, bool OriginalMethodAvailable, WhatsAppInboundChannel? Channel = null,
    bool OriginalMethodOwned = false, DateTime? OriginalMethodVerifiedAtUtc = null)
{
    internal (WhatsAppChatBase Chat, Guid? PreviousTeamId, DateTime? PreviousWaitingSinceUtc)? WaitingChange { get; set; }

    public override string ToString() => nameof(WhatsAppInboundContext);
}
/// <summary>Una entrada reclamada; con organización, se procesa dentro de su alcance (decisión 4 de la E11). <c>IsFlowReply</c> encamina <c>nfm_reply</c> sin pasar por el bot (E14, §6.7).</summary>
public sealed record WhatsAppInboundClaim(Guid MessageId, Guid LeaseId, Guid? OrganizationId = null, bool IsFlowReply = false);
/// <summary>El número que recibió la entrada; la organización es null en el de Plataforma.</summary>
public sealed record WhatsAppInboundChannel(Guid Id, Guid? OrganizationId, string PhoneNumberId, WhatsAppNumberStatus Status,
    bool ConsultationsEnabled, string UsageTimeZoneId, Guid? CompanyId = null);
public sealed record WhatsAppInboundHint(Guid MessageId, string? WaId, Guid? OriginalUserId, Guid? OriginalMethodId)
{
    public override string ToString() => nameof(WhatsAppInboundHint);
}
