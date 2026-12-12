namespace ArquitecturaBaseMultitenant.Domain.Forms;

public enum FormRuleEvent { Received, Approved, Rejected }

public enum FormRuleActionKind
{
    RequestApproval,
    BuildPdf,
    NotifySubmitter,
    NotifyRole,
    NotifyMember,
    SendEmail,
    SendCustomerPdf,
}

public enum FormEmailRecipientKind { Submitter, Role, Member, Address, Answer }

public sealed record FormRuleCondition(Guid FieldId, string Operator, IReadOnlyList<string> Values)
{
    public override string ToString() => nameof(FormRuleCondition);
}

public sealed record FormRuleTemplate(Guid TemplateId, IReadOnlyList<string> Variables)
{
    public override string ToString() => nameof(FormRuleTemplate);
}

public sealed record FormRuleEmailRecipient(FormEmailRecipientKind Kind, Guid? RoleId, Guid? UserId,
    string? Address, Guid? FieldId)
{
    public override string ToString() => nameof(FormRuleEmailRecipient);
}

public sealed record FormRuleAction(FormRuleActionKind Kind)
{
    public Guid? RoleId { get; init; }
    public Guid? UserId { get; init; }
    public Guid? FieldId { get; init; }
    public string? Text { get; init; }
    public FormRuleTemplate? Template { get; init; }
    public FormRuleEmailRecipient? EmailRecipient { get; init; }
    public bool? AttachPdf { get; init; }
    /// <summary>Si se omite, quien cargó o corrigió no puede decidir.</summary>
    public bool? SubmitterMayDecide { get; init; }
    /// <summary>Si se omite, el motivo del rechazo es obligatorio.</summary>
    public bool? RejectReasonRequired { get; init; }

    public override string ToString() => nameof(FormRuleAction);
}

public sealed record FormRule(FormRuleEvent Event, IReadOnlyList<FormRuleCondition> Conditions,
    IReadOnlyList<FormRuleAction> Actions)
{
    public override string ToString() => nameof(FormRule);
}
