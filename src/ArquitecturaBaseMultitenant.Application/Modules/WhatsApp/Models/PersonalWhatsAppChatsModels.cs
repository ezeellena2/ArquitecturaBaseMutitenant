namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public enum PersonalWhatsAppOrganizationStatus { Active, Suspended }

public enum PersonalWhatsAppChatLink { Linked, Unlinked, NoChat }

public sealed record PersonalWhatsAppChatResponse(Guid OrganizationId, string OrganizationName,
    PersonalWhatsAppOrganizationStatus OrganizationStatus, PersonalWhatsAppChatLink Link, DateTime? NoticesUntilUtc,
    Guid? LinkId, string? DisplayNumber);

public enum WhatsAppFormRecordAfterKind { Corrected, Voided }

public sealed record WhatsAppFormRecordAfterResponse(WhatsAppFormRecordAfterKind Kind, string DisplayNumber);
