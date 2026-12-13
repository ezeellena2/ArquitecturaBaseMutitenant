using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

internal sealed class DisabledStructuredDocumentAuthor : IStructuredDocumentAuthor
{
    public Task<Result<StructuredDocumentAuthoringResult>> ProposeAsync(StructuredDocumentAuthoringInput input, CancellationToken ct) =>
        Task.FromResult(Result.Failure<StructuredDocumentAuthoringResult>(StructuredAuthoringErrors.SettingsNotConfigured));
}
