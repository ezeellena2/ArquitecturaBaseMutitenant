using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Una organización por vez, o lo que no es de ninguna.</summary>
public enum WorkScopeKind
{
    [JsonStringEnumMemberName("business")] Business,
    [JsonStringEnumMemberName("platform")] Platform,
}

/// <summary>Por qué se abre la consulta. Es una lista cerrada para que el motivo no lleve datos de nadie.</summary>
public enum WorkScopeReason
{
    [JsonStringEnumMemberName("incident")] Incident,
    [JsonStringEnumMemberName("organizationRequest")] OrganizationRequest,
    [JsonStringEnumMemberName("control")] Control,
}

public sealed record OpenWorkScopeRequest(WorkScopeKind? Kind, Guid? TenantId, WorkScopeReason? Reason);

/// <summary>La referencia va firmada y vence. Se manda en <c>X-Case-Scope</c>, nunca en la dirección.</summary>
public sealed record WorkScopeResponse(string Scope, DateTime ExpiresAtUtc)
{
    public override string ToString() => nameof(WorkScopeResponse);
}

public sealed record ListWorkCasesRequest(string? FunctionKey, WorkState? State, string? Cursor);

/// <summary>Un caso se nombra con una referencia corta, sin la etiqueta que escribió la organización.</summary>
public sealed record WorkCaseResponse(string CaseRef, string FunctionKey, string FunctionName, WorkState State, string Label, DateTime SinceUtc);

public sealed record WorkCaseDetailResponse(string CaseRef, string FunctionKey, string FunctionName, WorkState State, string Label,
    DateTime SinceUtc, IReadOnlyList<WorkCaseStepResponse> History, WorkCaseSummaryResponse? Summary, string NextStep,
    CursorResult<WorkCasePartResponse> Parts, WorkCaseFollowUpResponse FollowUp, IReadOnlyList<WorkCaseAction> Actions);

public sealed record WorkCaseStepResponse(DateTime AtUtc, string Text);

/// <summary>Cada tipo de caso completa lo suyo y deja lo demás sin valor. Sin resumen, solo se conoce lo que dice la cola.</summary>
public sealed record WorkCaseSummaryResponse
{
    public int? Recipients { get; init; }
    public int? Accepted { get; init; }
    public int? Delivered { get; init; }
    public int? Deleted { get; init; }
    public int? Pending { get; init; }
    public DateTime? LastAttemptAtUtc { get; init; }
    public int? ThresholdPercent { get; init; }
    public DateOnly? Month { get; init; }
    public bool? HasRecipient { get; init; }
}

/// <summary>Lo que contestó Meta sobre un envío. Aceptado no quiere decir entregado.</summary>
public enum WorkCasePartStatus
{
    [JsonStringEnumMemberName("accepted")] Accepted,
    [JsonStringEnumMemberName("unconfirmed")] Unconfirmed,
    [JsonStringEnumMemberName("pending")] Pending,
    [JsonStringEnumMemberName("failed")] Failed,
}

public sealed record WorkCasePartResponse(string Label, WorkCasePartStatus Status);

/// <summary>El seguimiento sin el nombre del operador. La versión se manda al tomar, cerrar o conciliar.</summary>
public sealed record WorkCaseFollowUpResponse(int Version, bool Taken, bool Mine, DateTime? TakenAtUtc, WorkCaseOutcome? Outcome, DateTime? ResolvedAtUtc);

/// <summary>Lo que admite el caso como está. El permiso de cada acción se controla aparte.</summary>
public enum WorkCaseAction
{
    [JsonStringEnumMemberName("take")] Take,
    [JsonStringEnumMemberName("release")] Release,
    [JsonStringEnumMemberName("reconcile")] Reconcile,
    [JsonStringEnumMemberName("recover")] Recover,
}

public sealed record FollowWorkCaseRequest(int? Version, string? Reason);

public sealed record ReconcileWorkCaseRequest(int? Version, WorkCaseOutcome? Outcome, string? Reason);

/// <summary>Qué se volvería a pedir y qué queda afuera. La referencia vence y deja de valer si algo cambia.</summary>
public sealed record WorkCaseRecoveryPreviewResponse(int Recoverable, int InUse, int Busy, string? Preview, DateTime ExpiresAtUtc)
{
    public override string ToString() => nameof(WorkCaseRecoveryPreviewResponse);
}

public sealed record RecoverWorkCaseRequest(string? Preview, string? Reason)
{
    public override string ToString() => nameof(RecoverWorkCaseRequest);
}

public sealed record WorkCaseRecoveryResponse(int Requested);
