using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>Autoría sin escritura: herramientas e historial de propuestas del Asistente.</summary>
public interface IStructuredAuthoring
{
    Task<Result<StructuredAuthoringSnapshot>> ReadAsync(StructuredAuthoringRead read, CancellationToken ct);
    Task<Result<StructuredAuthoringSpreadsheetSample>> ReadSpreadsheetAsync(string fileName, Stream content, CancellationToken ct);
    Task<Result<StructuredAuthoringDraft>> ProposeAsync(StructuredAuthoringRequest request, CancellationToken ct);
    IReadOnlyList<Guid> ChangedFormQuestionIds(StructuredAuthoringDraft previous, StructuredAuthoringDraft current) => [];
    JsonElement? ProjectFormPreview(JsonElement content, IReadOnlyDictionary<Guid, string>? catalogNames,
        JsonElement? example, bool canReadTemplates) => content;
    Task<Result<StructuredAuthoringPreparedExample>> PrepareExampleAsync(string mediaType, Stream content, bool includeTemplates, CancellationToken ct);
    Task<Result> CheckDeclineAsync(StructuredAuthoringDecline decline, CancellationToken ct);
    Task<IReadOnlyList<StructuredAuthoringAvailability>> InspectAsync(IReadOnlyCollection<StructuredAuthoringStateCheck> proposals,
        CancellationToken ct);
    Task<Result<IReadOnlyList<StructuredAuthoringOutcome>>> GetOutcomesAsync(IReadOnlyCollection<Guid> proposalIds, CancellationToken ct);
}
