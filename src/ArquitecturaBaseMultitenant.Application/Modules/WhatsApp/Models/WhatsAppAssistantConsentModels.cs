namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Un teléfono de la cuenta y su permiso vigente. <c>LastInboundAtUtc</c> es lo último que escribió desde ese número.</summary>
public sealed record WhatsAppAssistantConsentPhone(Guid Id, string Ending, DateTime? AllowedAtUtc, DateTime? LastInboundAtUtc, bool RequiresPersonal);

public sealed record WhatsAppAssistantConsentMemberRow(IReadOnlyList<WhatsAppAssistantConsentPhone> Phones, string? FormerPhoneEnding);

public sealed record WhatsAppAssistantConsentLinkRow(Guid OrganizationId, string OrganizationName, bool Linked, string? Ending,
    DateTime? AllowedAtUtc, DateTime? LastInboundAtUtc);

/// <summary>Un renglón de «Tu Asistente por WhatsApp» en Mi cuenta.</summary>
public sealed record WhatsAppAssistantPhoneResponse(Guid Id, string Ending, DateTime? AllowedAtUtc, DateTime? PendingQuestionAtUtc)
{
    /// <summary>La cuenta tiene espacio Personal y falta vincular ese chat: se permite desde Personal › Mensajes.</summary>
    public bool RequiresPersonal { get; init; }
}

/// <summary>La caja de Mi cuenta. Con <c>Enabled</c> en false no se puede permitir y solo trae los teléfonos ya permitidos, para cortarlos.</summary>
public sealed record WhatsAppAssistantConsentResponse(bool Enabled, IReadOnlyList<WhatsAppAssistantPhoneResponse> Phones, string? FormerPhoneEnding)
{
    /// <summary>El aviso vigente que se muestra y se manda al permitir.</summary>
    public string? NoticeVersion { get; init; }
}

/// <summary>El mismo permiso para un chat de «Mensajes», desde el espacio Personal.</summary>
public sealed record PersonalWhatsAppAssistantConsentResponse(bool Enabled, string OrganizationName, bool Linked, string? Ending,
    DateTime? AllowedAtUtc, DateTime? PendingQuestionAtUtc)
{
    public string? NoticeVersion { get; init; }
}

/// <summary>Los permisos vigentes de un miembro, para cortarlos desde su ficha.</summary>
public sealed record WhatsAppMemberAssistantResponse(IReadOnlyList<WhatsAppMemberAssistantPhoneResponse> Phones);

public sealed record WhatsAppMemberAssistantPhoneResponse(string Ending, DateTime AllowedAtUtc);

/// <summary>La decisión sobre un teléfono de la cuenta. Permitir acepta también el aviso de IA de esa versión.</summary>
public sealed record UpdateWhatsAppAssistantPhoneRequest(Guid? PhoneId, bool? Allowed, string? NoticeVersion)
{
    public override string ToString() => nameof(UpdateWhatsAppAssistantPhoneRequest);
}

public sealed record UpdateWhatsAppAssistantLinkRequest(bool? Allowed, string? NoticeVersion);
