using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Arista inmutable de una revisión, indexada por el destino para contar vínculos y recorrer ciclos.</summary>
public sealed class FormSuggestionTarget : ITenantOwned
{
    private FormSuggestionTarget() { }

    public Guid TenantId { get; private set; }
    public Guid SuggestionSetId { get; private set; }
    public Guid SourceDefinitionId { get; private set; }
    public Guid SuggestionId { get; private set; }
    public Guid DestinationDefinitionId { get; private set; }

    public static FormSuggestionTarget Create(FormSuggestionSet set, Guid suggestionId, Guid destinationId)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (suggestionId == Guid.Empty || destinationId == Guid.Empty || destinationId == set.DefinitionId)
            throw new ArgumentException("A distinct destination and suggestion are required.");
        return new FormSuggestionTarget
        {
            SuggestionSetId = set.Id,
            SourceDefinitionId = set.DefinitionId,
            SuggestionId = suggestionId,
            DestinationDefinitionId = destinationId,
        };
    }
}
