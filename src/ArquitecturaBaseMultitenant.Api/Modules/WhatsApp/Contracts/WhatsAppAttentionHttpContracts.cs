using ArquitecturaBaseMultitenant.Api.Contracts.Common;
using ArquitecturaBaseMultitenant.Api.Json;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;

public sealed record WhatsAppPagedHttpQuery(int? Page, int? PageSize, string? Search);

/// <summary>sort es el id de una columna con un dato de la tabla (264), con «-» delante para el sentido inverso.</summary>
public sealed record WhatsAppTeamListHttpQuery(int? Page, int? PageSize, string? Search, string? Sort);

public sealed record WhatsAppVersionHttpQuery(uint? Version);

/// <summary>
/// Lo que devuelve el alta embebida de Meta: el código vive 30 segundos y nunca se registra. En coexistencia phoneNumberId
/// es opcional; en el paso 2 de selección multi-número llegan <c>selectionToken</c> y <c>selectedPhoneNumberId</c>.
/// </summary>
public sealed record ConnectWhatsAppNumberHttpRequest([property: RawText] string? Code, [property: RawText] string? PhoneNumberId,
    [property: RawText] string? WabaId, Guid? CompanyId, bool? Coexistence,
    Guid? ExpectedChannelId = null, [property: RawText] string? SelectionToken = null, [property: RawText] string? SelectedPhoneNumberId = null)
{
    public override string ToString() => nameof(ConnectWhatsAppNumberHttpRequest);
}

public sealed record ConnectPlatformWhatsAppNumberHttpRequest([property: RawText] string? Code, [property: RawText] string? PhoneNumberId,
    [property: RawText] string? WabaId, bool? Coexistence,
    Guid? ExpectedChannelId = null, [property: RawText] string? SelectionToken = null, [property: RawText] string? SelectedPhoneNumberId = null)
{
    public override string ToString() => nameof(ConnectPlatformWhatsAppNumberHttpRequest);
}

public sealed record CheckWhatsAppNumberHttpRequest(uint? Version);

public sealed record UpdateWhatsAppNumberHttpRequest(Guid? CompanyId, uint? Version);

public sealed record UpdatePlatformWhatsAppNumberHttpRequest(bool? ConsultationsEnabled, uint? Version);

/// <summary>La configuración de WhatsApp de la plataforma (B18 y E14, 270), con su versión; <c>maxFlowSessionHours</c> es opcional para convivir entre versiones (0060).</summary>
public sealed record UpdatePlatformWhatsAppSettingsHttpRequest(IReadOnlyList<string>? AllowedCountries, int? ChatRetentionDays,
    int? MaxOrganizationChatRetentionDays, uint? Version, int? MaxFlowSessionHours = null);

/// <summary>La configuración de WhatsApp de la organización (B18 y E14, 270), con su versión; <c>flowSessionHours</c> es opcional para convivir entre versiones (0060).</summary>
public sealed record UpdateWhatsAppOrganizationSettingsHttpRequest(int? ChatRetentionDays, uint? Version, int? FlowSessionHours = null);

public sealed record UpdateWhatsAppBotHttpRequest(string? Welcome, string? OutOfHours, WhatsAppBotScheduleInput? Schedule,
    IReadOnlyList<WhatsAppBotMenuOptionInput>? Menu, bool? AskPromotions, bool? OfferAccountLink, Guid? EmployeesTeamId, uint? Version);

public sealed record UpdatePlatformWhatsAppBotHttpRequest(string? Welcome, string? OutOfHours, WhatsAppBotScheduleInput? Schedule,
    IReadOnlyList<WhatsAppBotMenuOptionInput>? Menu, uint? Version);

/// <summary>Plataforma no elige bandeja: sus equipos son de operadores (accountId); en la organización memberIds son miembros (memberId).</summary>
public sealed record CreateWhatsAppTeamHttpRequest(string? Name, WhatsAppInbox? Inbox, IReadOnlyList<Guid>? MemberIds, int? NotifyAfterMinutes);

/// <summary>memberIds reemplaza la lista entera (hasta 200): miembros (memberId) en la organización, operadores (accountId) en Plataforma.</summary>
public sealed record UpdateWhatsAppTeamHttpRequest(string? Name, IReadOnlyList<Guid>? MemberIds, int? NotifyAfterMinutes, uint? Version);

public sealed record WhatsAppConversationListHttpQuery(int? Page, int? PageSize, string? Search, Guid? TeamId, WhatsAppConversationFilter? State);

public sealed record WhatsAppConversationMessagesHttpQuery(int? Page, int? PageSize);

public sealed record SendWhatsAppMessageHttpRequest(string? Text)
{
    public override string ToString() => nameof(SendWhatsAppMessageHttpRequest);
}

public sealed record AddWhatsAppNoteHttpRequest(string? Text)
{
    public override string ToString() => nameof(AddWhatsAppNoteHttpRequest);
}

public sealed record TransferWhatsAppConversationHttpRequest(Guid? TeamId, Guid? MemberId, uint? Version);

public sealed record SendWhatsAppTemplateHttpRequest(Guid? TemplateId, IReadOnlyList<string>? Variables)
{
    public override string ToString() => nameof(SendWhatsAppTemplateHttpRequest);
}

/// <summary>Mandar un formulario desde una conversación de la organización (E14, §5); <c>text</c> en <c>null</c> usa el mensaje por defecto (T10).</summary>
public sealed record SendWhatsAppFormHttpRequest(Guid? DefinitionId, Guid? VersionId, string? Text)
{
    public override string ToString() => nameof(SendWhatsAppFormHttpRequest);
}

/// <summary>Las tablas de la ficha de un contacto: sort es el id de una columna con un dato (264), con «-» delante para el sentido inverso.</summary>
public sealed record WhatsAppContactChildListHttpQuery(int? Page, int? PageSize, string? Search, string? Sort);

public sealed record WhatsAppContactListHttpQuery(int? Page, int? PageSize, string? Search, string? Tag, WhatsAppConsent? Consent, string? Sort);

public sealed record UpdateWhatsAppContactHttpRequest(string? Name, IReadOnlyList<string>? Tags, WhatsAppConsent? Consent, uint? Version)
{
    public override string ToString() => nameof(UpdateWhatsAppContactHttpRequest);
}

public sealed record ImportWhatsAppContactsHttpRequest(IFormFile? File, string? Tag, bool? ConsentConfirmed = null)
{
    public override string ToString() => nameof(ImportWhatsAppContactsHttpRequest);
}

public sealed record WhatsAppTemplateListHttpQuery(int? Page, int? PageSize, string? Search, WhatsAppTemplateStatus? Status, string? Sort);

public sealed record PlatformWhatsAppTemplateListHttpQuery(int? Page, int? PageSize, string? Search, WhatsAppTemplateStatus? Status,
    WhatsAppTemplateGroup? Group, string? Sort);

public sealed record CreateWhatsAppTemplateHttpRequest(string? Name, WhatsAppTemplateCategory? Category, string? Language, string? Body,
    IReadOnlyList<WhatsAppTemplateVariableInput>? Variables)
{
    public WhatsAppTemplateHeaderFormat? HeaderFormat { get; init; }
}

public sealed record WhatsAppBroadcastListHttpQuery(int? Page, int? PageSize, string? Search, WhatsAppBroadcastStatus? Status, string? Sort);

/// <summary>search busca en los destinatarios de la difusión.</summary>
public sealed record WhatsAppBroadcastDetailHttpQuery(int? Page, int? PageSize, string? Search, WhatsAppRecipientStatus? Status, string? Sort);

public sealed record WhatsAppBroadcastEstimateHttpQuery(Guid? TemplateId, WhatsAppAudienceKind? Kind, string? Tag);

public sealed record CreateWhatsAppBroadcastHttpRequest(string? Name, Guid? TemplateId, IReadOnlyList<string>? Variables,
    WhatsAppAudienceInput? Audience, DateTime? ScheduledAtUtc, DateTime? SendUntilUtc = null);

public sealed record CancelWhatsAppBroadcastHttpRequest(uint? Version);

public sealed record ResumeWhatsAppBroadcastHttpRequest(uint? Version);

public sealed record RescheduleWhatsAppBroadcastHttpRequest(uint? Version, DateTime? ScheduledAtUtc, DateTime? SendUntilUtc);

/// <summary>
/// «Vincular y mandar»: cada teléfono con el país elegido, y la casilla «La persona aceptó recibir mensajes por WhatsApp»
/// (decisión 179). El back interpreta cada número y no revela si tiene cuenta.
/// </summary>
public sealed record WhatsAppPhoneImportHttpRequest(IReadOnlyList<PhoneInputHttpRequest>? Phones, Guid? CompanyId, IReadOnlyList<Guid>? RoleIds,
    bool? ConsentConfirmed)
{
    public override string ToString() => nameof(WhatsAppPhoneImportHttpRequest);
}

/// <summary>La vista previa: cada teléfono con el país elegido. No guarda ni manda nada, así que no pide la casilla.</summary>
public sealed record WhatsAppPhoneImportPreviewHttpRequest(IReadOnlyList<PhoneInputHttpRequest>? Phones, Guid? CompanyId, IReadOnlyList<Guid>? RoleIds)
{
    public override string ToString() => nameof(WhatsAppPhoneImportPreviewHttpRequest);
}
