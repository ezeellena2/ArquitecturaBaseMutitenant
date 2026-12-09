namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Estado y destino de un mismo número de Plataforma en una lectura.</summary>
public readonly record struct WhatsAppChannelSnapshot(bool IsEnabled, bool IsAttending, string? PhoneNumberId, Guid? PlatformChannelId);
