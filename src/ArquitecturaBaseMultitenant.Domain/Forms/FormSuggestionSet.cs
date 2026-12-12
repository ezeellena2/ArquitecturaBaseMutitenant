using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Revisión inmutable de las sugerencias y de las etiquetas que vio quien las guardó.</summary>
public sealed class FormSuggestionSet : Entity, ITenantOwned
{
    private FormSuggestionSet() { }

    public Guid TenantId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public int Revision { get; private set; }
    public string SuggestionsJson { get; private set; } = "[]";
    public string EditorSnapshotJson { get; private set; } = "{}";
    public Guid CreatedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static FormSuggestionSet Seal(Guid definitionId, int revision, string suggestions, string editorSnapshot, Guid userId, DateTime atUtc)
    {
        if (definitionId == Guid.Empty || userId == Guid.Empty) throw new ArgumentException("A definition and author are required.");
        ArgumentOutOfRangeException.ThrowIfLessThan(revision, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(suggestions);
        ArgumentException.ThrowIfNullOrWhiteSpace(editorSnapshot);
        if (atUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(atUtc));

        return new FormSuggestionSet
        {
            DefinitionId = definitionId,
            Revision = revision,
            SuggestionsJson = suggestions,
            EditorSnapshotJson = editorSnapshot,
            CreatedByUserId = userId,
            CreatedAtUtc = atUtc,
        };
    }
}
