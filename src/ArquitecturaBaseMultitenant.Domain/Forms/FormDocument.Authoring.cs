namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed partial class FormDocument
{
    public Guid? BuiltDefinitionId { get; private set; }
    public string? AuthoringProposal { get; private set; }

    public void SealAuthoringProposal(string proposal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(proposal);
        if (State != FormDocumentState.Unclassified || BuiltDefinitionId is not null)
            throw new InvalidOperationException("The document is no longer available for authoring.");
        AuthoringProposal = proposal;
    }

    public void BindBuiltDefinition(Guid definitionId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(definitionId, Guid.Empty);
        if (State != FormDocumentState.Unclassified || BuiltDefinitionId is not null || AuthoringProposal is null)
            throw new InvalidOperationException("The source document must retain its unconfirmed proposal.");
        BuiltDefinitionId = definitionId;
    }

    private void DropUnusedAuthoringProposal()
    {
        if (BuiltDefinitionId is null) AuthoringProposal = null;
    }
}
