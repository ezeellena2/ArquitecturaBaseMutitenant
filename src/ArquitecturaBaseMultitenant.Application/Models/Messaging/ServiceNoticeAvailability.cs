namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Indicadores transitorios para las preferencias de avisos de servicio.</summary>
public sealed record ServiceNoticeAvailability(bool PhoneVerified, bool WhatsappAvailable, bool WindowOpen, bool TemplateAvailable);
