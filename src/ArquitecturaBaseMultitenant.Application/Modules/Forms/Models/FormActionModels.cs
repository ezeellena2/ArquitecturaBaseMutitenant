using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormActionReadyRow(Guid Id, FormActionExecutionState State);
public sealed record FormActionRecipientDeliveryRow(FormActionRecipientState State, string? FailureCode, DateTime? ReviewedAtUtc,
    Guid? ReviewedBy = null);

public sealed record FormActionContext(FormActionExecution Execution, FormRecord Record, FormRuleAction Action)
{
    public override string ToString() => nameof(FormActionContext);
}

public sealed record FormActionOutcome(FormActionExecutionState State, string? FailureCode = null)
{
    public static FormActionOutcome Done { get; } = new(FormActionExecutionState.Done);
    public static FormActionOutcome NotApplicable { get; } = new(FormActionExecutionState.NotApplicable);
}

public enum FormActionCommitStatus
{
    NotApplied,
    Applied,
    Unknown,
}
