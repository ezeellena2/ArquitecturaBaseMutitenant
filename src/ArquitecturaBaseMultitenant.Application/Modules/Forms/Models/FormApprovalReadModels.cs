using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Alcance asignado por el servicio, con los roles vigentes del miembro.</summary>
public sealed record FormApprovalViewer(Guid UserId, IReadOnlyList<Guid> RoleIds, bool CanReadRecords);

public sealed record FormApprovalPageRequest : PagedRequest
{
    public Guid? FolderId { get; init; }
    public bool WithoutFolder { get; init; }
}

public sealed record FormApprovalContinuationRequest(string Direction = "next", int Limit = FormApprovalContinuationRequest.MaxLimit)
{
    public const int MaxLimit = 10;
}

public sealed record FormApprovalQueueRow(Guid TaskId, Guid RecordId, int Number, string Prefix, DateTime SubmittedAtUtc,
    string RoleName, string FormName, FormRespondentKind? RespondentKind, Guid? RespondentId, uint Version,
    bool ReasonRequired);

public sealed record FormApprovalQueueContinuationRow(IReadOnlyList<FormApprovalQueueRow> Items, int Position, int Total);

public sealed record FormApprovalGroupRow
{
    public required Guid DefinitionId { get; init; }
    public required string Name { get; init; }
    public required int Count { get; init; }
    public required Guid FirstTaskId { get; init; }
    public required Guid LastTaskId { get; init; }
    public required DateTime FirstRequestedAtUtc { get; init; }
    public required DateTime LastRequestedAtUtc { get; init; }
}

/// <summary>Conteos por formulario y primera tarea vigente del aprobador, sin datos del solicitante.</summary>
public sealed record FormApprovalSummary(IReadOnlyList<PendingFormApprovalsResponse> Forms, int TotalForms,
    bool HasNext, string? OldestNumber, DateTime? OldestRequestedAtUtc)
{
    // Una corrección puede conservar el mismo número. La identificación de la tarea queda dentro del turno.
    internal Guid? OldestTaskId { get; init; }
}
