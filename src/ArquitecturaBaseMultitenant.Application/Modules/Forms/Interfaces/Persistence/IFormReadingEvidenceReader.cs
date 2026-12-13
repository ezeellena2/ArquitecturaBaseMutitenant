using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormReadingEvidenceReader
{
    Task<IReadOnlyList<FormReadingCountRow>> ListFieldCountsAsync(Guid definitionId, DateTime afterUtc, CancellationToken ct);
    Task<PagedResult<FormReadingExampleRow>> ReadExamplesAsync(Guid definitionId, DateTime afterUtc,
        PagedRequest request, CancellationToken ct);
}

public sealed record FormReadingCountRow(Guid FieldId, int Read, int Confirmed, int Corrected);

public sealed record FormReadingExampleRow(Guid DocumentId, Guid FieldId, string? Proposed, string? Confirmed,
    Guid CorrectedByUserId, DateTime CorrectedAtUtc)
{
    public override string ToString() => nameof(FormReadingExampleRow);
}
