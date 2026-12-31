using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;

/// <summary>La persona guarda los tres motivos para la organización y el período vigentes.</summary>
public sealed record UpdateHelpdeskNoticePreferencesHttpRequest(bool? Reply, bool? Resolution, bool? Reopening, uint? Version);

/// <summary>El silencio del participante se levanta con un null explícito, nunca al omitir el campo.</summary>
public sealed record MuteHelpdeskHttpRequest([property: JsonRequired] DateTime? UntilUtc, uint? Version);
