namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record CreateFormDocumentDraft(Guid? ProposalId, Guid? TemplateId, string? Name, string? Prefix)
{
    public override string ToString() => nameof(CreateFormDocumentDraft);
}
