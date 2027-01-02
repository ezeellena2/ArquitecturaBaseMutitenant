namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;

/// <summary>Permitir o cortar el Asistente para un teléfono de la cuenta, desde Mi cuenta en Empresa.</summary>
public sealed record UpdateWhatsAppAssistantPhoneHttpRequest(Guid? PhoneId, bool? Allowed, string? NoticeVersion)
{
    public override string ToString() => nameof(UpdateWhatsAppAssistantPhoneHttpRequest);
}

/// <summary>Permitir o cortar el Asistente en un chat de «Mensajes».</summary>
public sealed record UpdateWhatsAppAssistantLinkHttpRequest(bool? Allowed, string? NoticeVersion);
