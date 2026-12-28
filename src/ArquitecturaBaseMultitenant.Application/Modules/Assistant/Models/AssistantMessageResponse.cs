using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// Un mensaje del historial y del SSE; <c>Proposal</c> es la propuesta del turno, si la hay (ADR 0068 §8), y <c>Report</c>, su
/// reporte (ADR 0074, pilar 2).
/// </summary>
public sealed record AssistantMessageResponse(Guid Id, AssistantMessageRole Role, string Text, AssistantMessageStatus Status, DateTime CreatedAtUtc, uint Version, IReadOnlyList<AssistantAttachmentSummaryResponse> Attachments, IReadOnlyList<AssistantLinkResponse> Links, AssistantRating? Rating,
    AssistantMessageProposalResponse? Proposal = null, AssistantMessageReportResponse? Report = null)
{
    /// <summary>La grabación transcrita de un mensaje del Inicio de la organización.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AssistantMessageAudioResponse? Audio { get; init; }

    /// <summary>Contexto de pantalla enviado con el mensaje de la persona, cuando existe y pertenece al acceso.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AssistantMessageContextResponse? Context { get; init; }

    /// <summary>Hasta tres enlaces «Ver…» a las pantallas de las lecturas que usó la respuesta.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<AssistantMessageSourceResponse>? Sources { get; init; }

    /// <summary>Hasta diez opciones tocables devueltas por el Asistente para continuar la conversación.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<AssistantMessageChoiceResponse>? Choices { get; init; }

    /// <summary>Consulta que produjo las opciones y cuyos permisos se deben volver a comprobar en el historial.</summary>
    [JsonIgnore]
    public string? ChoiceQuery { get; init; }

    /// <summary>El historial no debe reintentar una elección como texto libre.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsChoice => Selection is not null;

    [JsonIgnore]
    public AssistantMessageChoiceInput? Selection { get; init; }

    [JsonIgnore]
    public AssistantChoiceOrigin? ChoiceOrigin { get; init; }

    /// <summary>Fuentes persistidas pendientes de proyectar con permisos y cultura actuales.</summary>
    [JsonIgnore]
    public IReadOnlyList<AssistantStoredSource>? StoredSources { get; init; }

    internal string PromptText() => Audio is null ? Text : string.IsNullOrWhiteSpace(Text) ? Audio.Transcript : $"{Text}\n{Audio.Transcript}";
}
