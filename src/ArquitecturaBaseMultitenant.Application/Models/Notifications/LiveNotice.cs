namespace ArquitecturaBaseMultitenant.Application.Models.Notifications;

/// <summary>Tema interno que identifica también el permiso necesario para entregar el aviso.</summary>
public enum LiveNoticeKind
{
    Account = 1,
    PlatformOrganization,
    PlatformRecovery,
    WhatsAppCustomers,
    WhatsAppInternal,
    WhatsAppPlatform,
    WhatsAppPersonal,
    Assistant,
    Forms,
    FormPublicationNotification,
    IntegrationCredentialExpiry,
    FormWorkflowNotification,
    FormDocumentChanged,
    PlatformModuleRequest,
    Helpdesk,
    NoticeHistory,
}

public enum LiveNoticeAudience
{
    Tenant = 1,
    User,
    Platform,
}

/// <summary>El alcance va en el canal de Redis. El aviso contiene solo identificadores opacos.</summary>
public readonly record struct LiveNoticeAddress(LiveNoticeAudience Audience, Guid Id)
{
    public static LiveNoticeAddress Tenant(Guid id) => new(LiveNoticeAudience.Tenant, id);
    public static LiveNoticeAddress User(Guid id) => new(LiveNoticeAudience.User, id);
    public static LiveNoticeAddress Platform => new(LiveNoticeAudience.Platform, Guid.Empty);
}

public sealed record LiveNotice(LiveNoticeKind Kind, Guid Id, Guid? CompanyId = null);

public sealed record LiveNoticeDelivery(LiveNoticeAddress Address, LiveNotice Notice);
