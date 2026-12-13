using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

public interface IStructuredDocumentAuthor
{
    Task<Result<StructuredDocumentAuthoringResult>> ProposeAsync(StructuredDocumentAuthoringInput input, CancellationToken ct);
}

public sealed record StructuredDocumentAuthoringInput(StructuredDocumentContent Document, IReadOnlyList<StructuredDocumentTemplate> Templates,
    Func<CancellationToken, Task<bool>> IsCurrent)
{
    public override string ToString() => nameof(StructuredDocumentAuthoringInput);
}

public sealed record StructuredDocumentTemplate(Guid Id, string Name, string? Description);

public sealed record StructuredDocumentAuthoringResult(JsonElement Form, Guid? SimilarTemplateId, IReadOnlyList<StructuredCapturedValue>? Samples)
{
    public override string ToString() => nameof(StructuredDocumentAuthoringResult);
}
