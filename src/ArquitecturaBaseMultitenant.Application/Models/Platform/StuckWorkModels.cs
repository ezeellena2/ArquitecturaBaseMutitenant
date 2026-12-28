namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Estado agregado por función. Las cantidades desconocidas quedan ausentes, separadas del cero medido.</summary>
public sealed record StuckWorkResponse(DateTime ObservedAtUtc, int Attention, int? FirstPriority, int Older, bool LimitReached,
    IReadOnlyList<WorkFunctionResponse> Functions);

public sealed record WorkFunctionResponse(string Key, string Name, string Includes, string Measurement,
    WorkState State, bool NeedsAttention, bool Noticed, DateTime? SinceUtc, int Items, string Unit, bool LimitReached, int? Organizations, int? People,
    string Meanwhile, string NextStep, IReadOnlyList<WorkBreakdownResponse> Breakdown, IReadOnlyList<WorkJobResponse> Jobs,
    bool PeopleLimitReached, bool OrganizationsLimitReached);

public sealed record WorkBreakdownResponse(WorkState State, int Items, bool LimitReached, DateTime? SinceUtc);

public sealed record WorkJobResponse(string Id, string Name);

/// <summary>Solo informa las escuchas de la copia consultada, sin nombres de servidor ni datos de conexión.</summary>
public sealed record TechnicalWorkResponse(DateTime ObservedAtUtc, string Version, DateTime StartedAtUtc,
    bool PublisherConnected, IReadOnlyList<WorkQueueResponse> Queues, IReadOnlyList<WorkMessageResponse> Messages,
    int Older, bool LimitReached);

public sealed record WorkQueueResponse(string Queue, bool Enabled, bool Listening);

public sealed record WorkMessageResponse(string Contract, string Queue, string FunctionName,
    WorkState State, int Items, bool LimitReached, DateTime? SinceUtc);
