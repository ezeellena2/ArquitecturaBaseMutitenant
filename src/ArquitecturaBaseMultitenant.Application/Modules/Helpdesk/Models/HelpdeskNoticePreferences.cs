using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Disponibilidad al consultar, sin exponer el teléfono. El silencio pertenece a un único pedido.</summary>
public sealed record HelpdeskNoticePreferencesResponse(bool Reply, bool Resolution, bool Reopening, uint Version,
    bool PhoneVerified, bool WhatsappAvailable, bool WindowOpen, bool TemplateAvailable,
    DateTime? MutedUntilUtc, uint? MuteVersion);

/// <summary>Los tres motivos se guardan juntos con la versión que vio la persona.</summary>
public sealed record UpdateHelpdeskNoticePreferencesRequest(bool? Reply, bool? Resolution, bool? Reopening, uint? Version);

/// <summary>Solo un null explícito levanta el silencio del pedido.</summary>
public sealed record MuteHelpdeskRequest([property: JsonRequired] DateTime? UntilUtc, uint? Version);
