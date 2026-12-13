using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Entrega por destinatario. La dirección y el texto armado se reciben cifrados y se pueden purgar sin borrar la ejecución.</summary>
public sealed class FormActionRecipient : Entity, ITenantOwned, IVersioned, IGrowsWithoutBound
{
    public const string ReviewedFailureCode = "Reviewed";
    public const string NoLongerInRoleFailureCode = "NoLongerInRole";

    private FormActionRecipient() { }

    public Guid TenantId { get; private set; }
    public Guid ExecutionId { get; private set; }
    public FormActionRecipientKind Kind { get; private set; }
    public FormActionRecipientChannel Channel { get; private set; }
    public Guid? UserId { get; private set; }
    public Guid? ContactId { get; private set; }
    public Guid? LocationAccountId { get; private set; }
    public string? Address { get; private set; }
    public string? RenderedText { get; private set; }
    public FormActionRecipientState State { get; private set; }
    public string? FailureCode { get; private set; }
    public Guid? OutboxMessageId { get; private set; }
    public uint Version { get; private set; }

    public static FormActionRecipient Create(Guid executionId, FormActionRecipientKind kind, FormActionRecipientChannel channel,
        Guid? userId, Guid? contactId, string? protectedAddress = null, string? protectedRenderedText = null) => new()
        {
            ExecutionId = executionId,
            Kind = kind,
            Channel = channel,
            UserId = userId,
            ContactId = contactId,
            Address = protectedAddress,
            RenderedText = protectedRenderedText,
            State = FormActionRecipientState.Pending,
        };

    public void UpdateDelivery(FormActionRecipientState state, string? failureCode = null)
    {
        State = state;
        FailureCode = failureCode;
    }

    public void SetOutboxMessage(Guid messageId) => OutboxMessageId = messageId;
    public void SetLocationAccount(Guid? accountId) => LocationAccountId = accountId;

    public void ForgetLocation()
    {
        LocationAccountId = null;
        RenderedText = null;
    }
    public void ReplaceAddress(string protectedAddress) => Address = protectedAddress;

    public void ForgetAccount()
    {
        UserId = null;
        Address = null;
        RenderedText = null;
    }
}
