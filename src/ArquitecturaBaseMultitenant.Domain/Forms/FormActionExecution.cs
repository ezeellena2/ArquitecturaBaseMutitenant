using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// El resultado de una acción de una revisión sellada y su lugar en el turno de la organización (ADR 0080, KAN-700): la fila es
/// el trabajo pendiente. <see cref="NextAttemptAtUtc"/> dice cuándo la vuelve a mirar el turno (ejecutar, consultar una en duda
/// o avisar una frenada, según su estado); nula, no tiene nada que hacer. <see cref="Attempts"/> cuenta las fallas de la etapa
/// en curso y vuelve a cero al empezar otra.
/// </summary>
public sealed class FormActionExecution : Entity, ITenantOwned, IVersioned, IGrowsWithoutBound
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
    public int Attempts { get; private set; }
    public DateTime? NextAttemptAtUtc { get; private set; }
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
            // Solo la primera de cada regla vence ya: cada siguiente la despierta la anterior al terminar.
            NextAttemptAtUtc = position == 0 ? nowUtc : null,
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

    /// <summary>El turno la toma: no vence para nadie más hasta <paramref name="untilUtc"/>, salvo que la copia se caiga.</summary>
    public void Claim(DateTime untilUtc) => NextAttemptAtUtc = untilUtc;

    /// <summary>Le llega trabajo nuevo (otra etapa, un reintento pedido, la siguiente que ya puede correr): vence a más tardar en <paramref name="atUtc"/>.</summary>
    public void Wake(DateTime atUtc)
    {
        Attempts = 0;
        if (NextAttemptAtUtc is null || NextAttemptAtUtc > atUtc) NextAttemptAtUtc = atUtc;
    }

    /// <summary>Corre la próxima vez a <paramref name="atUtc"/> sin contar una falla (módulo apagado, consulta que sigue en duda).</summary>
    public void Postpone(DateTime atUtc) => NextAttemptAtUtc = atUtc;

    /// <summary>Anota una falla de la etapa en curso y su próxima vez.</summary>
    public void ScheduleRetry(DateTime atUtc)
    {
        Attempts++;
        NextAttemptAtUtc = atUtc;
    }

    /// <summary>No le queda nada que hacer al turno: sale de lo pendiente.</summary>
    public void Settle()
    {
        Attempts = 0;
        NextAttemptAtUtc = null;
    }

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
