using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Un solo instante y los mismos límites para todas las fuentes de una consulta.</summary>
public sealed record StuckWorkWindow(DateTime NowUtc, DateTime WindowStartUtc, int Limit,
    DateTime PublishBeforeUtc, DateTime ClaimBeforeUtc, DateTime ExpiredBeforeUtc,
    DateTime ReleasedBeforeUtc, DateTime WaitingBeforeUtc, DateTime ExpiredSinceUtc);

public sealed record WorkBacklogRow(string Key, int Items, int? Organizations, int? People, DateTime? SinceUtc, int Older);

public sealed record StuckWorkRow(IReadOnlyList<WorkFunctionRow> Functions, IReadOnlyList<PendingMessageRow> Messages);

public sealed record WorkFunctionRow(WorkFunction Function, IReadOnlyList<WorkJobResponse> Jobs);

public sealed record PendingMessageRow(string Contract, string Queue, WorkFunction Function,
    string Kind, int Items, int? Organizations, DateTime SinceUtc, bool Older);

public sealed record DispatchHostRow(string Version, DateTime StartedAtUtc, bool PublisherConnected,
    IReadOnlyList<WorkQueueResponse> Queues);
