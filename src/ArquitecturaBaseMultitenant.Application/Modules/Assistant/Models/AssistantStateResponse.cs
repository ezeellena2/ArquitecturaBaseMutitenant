using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// El estado del asistente para quien pide. <c>DailyResetTimeZoneId</c> es la zona en que corta el cupo del día (271): la de la
/// organización en el acceso de empresa y la del perfil fuera de una; la pantalla dice la hora de <c>DailyResetAtUtc</c> en ella.
/// </summary>
public sealed record AssistantStateResponse(bool Configured, bool CanConfigure, IReadOnlyList<AssistantModelOptionResponse> Models, IReadOnlyList<AssistantQuickQueryResponse> QuickQueries, int DailyLimit, DateTime DailyResetAtUtc, int? RemainingMessages, Money? MonthlyBudget, Money? UsedCost, string NoticeVersion, bool NoticeAccepted, int RetentionDays, long MaxAttachmentBytes, int MaxAttachments, AssistantBudgetProgressResponse? MonthlyBudgetProgress, string DailyResetTimeZoneId)
{
    public bool MonthlyLimitReached { get; init; }
    public DateTime? MonthlyResetAtUtc { get; init; }
    /// <summary>Si el servidor acepta y escribe turnos con referencia de pantalla (motor 6, ADR 0060).</summary>
    public bool Context { get; init; }

    /// <summary>Los tipos y el tamaño que admite la grabación en el Inicio de esta organización.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AssistantAudioRecordingResponse? AudioRecording { get; init; }
}

public sealed record AssistantAudioRecordingResponse(IReadOnlyList<string> MediaTypes, int MaxBytes);
