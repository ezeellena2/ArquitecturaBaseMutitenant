using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Una tarea del rol de organización. Los requisitos de decisión se copian de la revisión al abrirla.</summary>
public sealed class FormApprovalTask : Entity, ITenantOwned, IVersioned
{
    public const int MaxReasonLength = 500;

    private FormApprovalTask() { }

    public Guid TenantId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public Guid RecordId { get; private set; }
    public Guid RoleId { get; private set; }
    public FormApprovalState State { get; private set; }
    public DateTime RequestedAtUtc { get; private set; }
    public bool SubmitterMayDecide { get; private set; }
    public bool RejectReasonRequired { get; private set; }
    public DateTime? DecidedAtUtc { get; private set; }
    public Guid? DecidedByUserId { get; private set; }
    public Guid? PassedByUserId { get; private set; }
    public string? Reason { get; private set; }
    public uint Version { get; private set; }

    public static FormApprovalTask Create(Guid definitionId, Guid recordId, Guid roleId, DateTime requestedAtUtc,
        bool submitterMayDecide, bool rejectReasonRequired, Guid? passedByUserId = null) => new()
        {
            DefinitionId = definitionId,
            RecordId = recordId,
            RoleId = roleId,
            State = FormApprovalState.Open,
            RequestedAtUtc = requestedAtUtc,
            SubmitterMayDecide = submitterMayDecide,
            RejectReasonRequired = rejectReasonRequired,
            PassedByUserId = passedByUserId,
        };

    /// <summary>La excepción que quedó sellada habilita a quien cargó, corrigió o pasó la respuesta.</summary>
    public bool Excludes(Guid userId, FormRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return !SubmitterMayDecide && (record.RespondentUserId == userId || record.CorrectedByUserId == userId || PassedByUserId == userId);
    }

    public void RecordDecision(bool approved, string? reason, Guid userId, DateTime atUtc)
    {
        State = approved ? FormApprovalState.Approved : FormApprovalState.Rejected;
        Reason = reason;
        DecidedByUserId = userId;
        DecidedAtUtc = atUtc;
    }

    public void Close() => State = FormApprovalState.Closed;
}
