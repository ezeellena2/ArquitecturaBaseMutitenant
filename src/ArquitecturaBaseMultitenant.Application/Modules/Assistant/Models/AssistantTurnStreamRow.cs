using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record AssistantTurnStreamRow(Guid ConversationId, Guid UserMessageId, Guid AssistantMessageId,
    AssistantTurnStatus Status, int Sequence, string EventsJson, uint? AdmissionVersion, AssistantTurnBindingRow? Binding);

public sealed record AssistantTurnBindingRow(uint Version, Guid[] SubjectUserIds, string? SnapshotJson, DateTime CreatedAtUtc);

public sealed record AssistantTurnTitleRow(bool IsTitleManual, uint Version);
