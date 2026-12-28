using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant.Contracts;

/// <summary>Cuerpo HTTP para enviar un mensaje en una conversación del Asistente, con contexto de pantalla optativo.</summary>
public sealed record SendAssistantMessageHttpRequest(string? Text, IReadOnlyList<Guid>? AttachmentIds, uint? ConversationVersion)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AssistantMessageChoiceInput? Choice { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? AudioRequestId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AssistantAuthoringKind? AuthoringKind { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AssistantMessageContextHttpRequest? Context { get; init; }

    public override string ToString() => "SendAssistantMessageHttpRequest { [REDACTED] }";
}

/// <summary>Contexto de pantalla enviado por el cliente al preguntar desde el ícono del Asistente.</summary>
public sealed record AssistantMessageContextHttpRequest(string? Screen,
    AssistantMessageContextRecordHttpRequest? Record = null,
    bool? Filtered = null,
    bool? Unsaved = null)
{
    public override string ToString() => "AssistantMessageContextHttpRequest { [REDACTED] }";
}

/// <summary>Identificador del registro que mostraba la pantalla desde donde se envió la pregunta.</summary>
public sealed record AssistantMessageContextRecordHttpRequest(string? Type, string? Id, string? ParentId = null)
{
    public override string ToString() => "AssistantMessageContextRecordHttpRequest { [REDACTED] }";
}
