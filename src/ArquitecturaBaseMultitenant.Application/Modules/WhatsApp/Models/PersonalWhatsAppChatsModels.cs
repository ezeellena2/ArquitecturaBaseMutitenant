using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record PersonalWhatsAppChatListRequest : PagedRequest;

public sealed record VerifyPersonalWhatsAppChatRequest(string? Code)
{
    public override string ToString() => nameof(VerifyPersonalWhatsAppChatRequest);
}

public enum PersonalWhatsAppOrganizationStatus { Active, Suspended }

public enum PersonalWhatsAppChatLink { Linked, Unlinked, NoChat }

public sealed record PersonalWhatsAppChatResponse(Guid OrganizationId, string OrganizationName,
    PersonalWhatsAppOrganizationStatus OrganizationStatus, PersonalWhatsAppChatLink Link, DateTime? NoticesUntilUtc,
    Guid? LinkId, string? DisplayNumber);

public enum WhatsAppFormRecordAfterKind { Corrected, Voided }

public sealed record WhatsAppFormRecordAfterResponse(WhatsAppFormRecordAfterKind Kind, string DisplayNumber);
