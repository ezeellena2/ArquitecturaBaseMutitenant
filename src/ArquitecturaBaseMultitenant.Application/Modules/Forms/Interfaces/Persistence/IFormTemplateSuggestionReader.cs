namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormTemplateSuggestionReader
{
    Task<string?> FindSnapshotAsync(Guid templateId, int version, CancellationToken ct);

    Task<IReadOnlyList<FormSuggestedOptionRow>> ListOptionsAsync(IReadOnlyCollection<FormSuggestionOptionKey> keys, CancellationToken ct);
}

public readonly record struct FormSuggestionOptionKey(Guid CatalogId, string Code);

public sealed record FormSuggestedOptionRow(Guid CatalogId, string Code, Guid Id, string Label, bool Available);
