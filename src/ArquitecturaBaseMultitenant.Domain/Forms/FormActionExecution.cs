using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>El resultado de una acción de una revisión sellada. Wolverine conserva la entrega y sus reintentos técnicos.</summary>
public sealed class FormActionExecution : Entity, ITenantOwned, IVersioned
{
    private FormActionExecution() { }

    public Guid TenantId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public Guid RecordId { get; private set; }
    public Guid RuleSetId { get; private set; }
    public FormRuleEvent Event { get; private set; }
    public Guid RuleId { get; private set; }
    public Guid ActionId { get; private set; }
    public short Position { get; private set; }
    public FormRuleActionKind Kind { get; private set; }
    public FormActionExecutionState State { get; private set; }
    public string? FailureCode { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public string? TraceParent { get; private set; }
    public DateTime? StallNoticedAtUtc { get; private set; }
    public FormExecutionLastRequestKind? LastRequestKind { get; private set; }
    public Guid? LastRequestedByUserId { get; private set; }
    public DateTime? LastRequestedAtUtc { get; private set; }
    public uint Version { get; private set; }

    public bool Unresolved => IsUnresolved(State);

    // El filtro de persistencia usa los mismos estados. Los consumidores solo llegan a Uncertain cuando esperan intervención.
    public static bool IsUnresolved(FormActionExecutionState state) => state is FormActionExecutionState.Failed or FormActionExecutionState.Uncertain;

    public static FormActionExecution Create(Guid definitionId, Guid recordId, Guid ruleSetId, FormSealedRule rule,
        FormSealedRuleAction action, short position, DateTime nowUtc, string? traceParent)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        return new FormActionExecution
        {
            DefinitionId = definitionId,
            RecordId = recordId,
            RuleSetId = ruleSetId,
            Event = rule.Event,
            RuleId = rule.Id,
            ActionId = action.Id,
            Position = position,
            Kind = action.Definition.Kind,
            State = FormActionExecutionState.Pending,
            CreatedAtUtc = nowUtc,
            TraceParent = traceParent,
        };
    }

    public void Start() => SetState(FormActionExecutionState.InProgress);
    public void Complete() => SetState(FormActionExecutionState.Done);
    public void Fail(string failureCode) => SetState(FormActionExecutionState.Failed, failureCode);
    public void MarkUncertain(string? failureCode = null) => SetState(FormActionExecutionState.Uncertain, failureCode);
    public void Skip(string? reason = null) => SetState(FormActionExecutionState.NotApplicable, reason);

    public void RequestRetry(FormExecutionLastRequestKind kind, Guid userId, DateTime nowUtc)
    {
        RecordRequest(kind, userId, nowUtc);
        SetState(FormActionExecutionState.Pending);
    }

    public void RecordRecipientRetry(Guid userId, DateTime nowUtc) => RecordRequest(FormExecutionLastRequestKind.RetryRecipient, userId, nowUtc);

    public void MarkStallNoticed(DateTime nowUtc) => StallNoticedAtUtc ??= nowUtc;

    private void RecordRequest(FormExecutionLastRequestKind kind, Guid userId, DateTime nowUtc)
    {
        LastRequestKind = kind;
        LastRequestedByUserId = userId;
        LastRequestedAtUtc = nowUtc;
    }

    private void SetState(FormActionExecutionState state, string? failureCode = null)
    {
        State = state;
        FailureCode = failureCode;
    }
}
