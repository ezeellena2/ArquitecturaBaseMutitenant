using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>Permiso de una persona sin espacio Personal. Conserva el método verificado y solo su terminación.</summary>
public sealed class WhatsAppMemberAssistantAccess : Entity, ITenantOwned, IAuditable
{
    public const int EndingLength = 4;

    private WhatsAppMemberAssistantAccess() { }

    public Guid TenantId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public Guid UserId { get; private set; }
    [NotAudited] public Guid PeriodId { get; private set; }
    [NotAudited] public Guid PhoneId { get; private set; }
    [NotAudited] public string Ending { get; private set; } = string.Empty;
    public DateTime AllowedAtUtc { get; private set; }
    public string NoticeVersion { get; private set; } = string.Empty;

    public static WhatsAppMemberAssistantAccess Allow(Guid userId, Guid periodId, LoginMethod phone, string noticeVersion, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(phone);
        ArgumentException.ThrowIfNullOrWhiteSpace(noticeVersion);
        if (userId == Guid.Empty || periodId == Guid.Empty || phone.UserId != userId
            || phone.Type != LoginMethodType.Phone || phone.VerifiedAtUtc is not { } verified || verified > nowUtc)
            throw new ArgumentException("The current member and a verified phone are required.", nameof(phone));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        return new()
        {
            UserId = userId,
            PeriodId = periodId,
            PhoneId = phone.Id,
            Ending = phone.Value[^EndingLength..],
            NoticeVersion = noticeVersion,
            AllowedAtUtc = nowUtc,
        };
    }

    public bool MoveTo(WhatsAppConversationLink link, WhatsAppChat chat, Guid periodId, Guid phoneId)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(chat);
        if (periodId != PeriodId || phoneId != PhoneId || chat.Inbox != WhatsAppInbox.Internal
            || chat.MemberUserId != UserId || link.AccountId != UserId || link.ChatId != chat.Id
            || link.AssistantAllowedAtUtc is not null || chat.TenantId != Guid.Empty && chat.TenantId != TenantId
            || link.BusinessTenantId != Guid.Empty && link.BusinessTenantId != TenantId)
            return false;

        // El permiso ya se otorgó en Empresa. Copiar mensajes sigue exigiendo que confirme la vinculación.
        link.AllowAssistant(AllowedAtUtc);
        return true;
    }
}
