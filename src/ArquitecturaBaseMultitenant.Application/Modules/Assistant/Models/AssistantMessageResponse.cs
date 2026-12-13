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

    internal string PromptText() => Audio is null ? Text : string.IsNullOrWhiteSpace(Text) ? Audio.Transcript : $"{Text}\n{Audio.Transcript}";
}
