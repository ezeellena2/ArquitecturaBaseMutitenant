namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>La propuesta se recupera de la última tarjeta sellada del chat y se liga a la cuenta vinculada.</summary>
public sealed record StructuredAuthoringCreate(Guid LinkedUserId, StructuredAuthoringProposal Proposal)
{
    public override string ToString() => nameof(StructuredAuthoringCreate);
}

public sealed record StructuredAuthoringCreated(Guid Id, StructuredAuthoringKind Kind, string ReviewPath);
