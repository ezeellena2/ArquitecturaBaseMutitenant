using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Separa los datos de lectura y presentación del candidato que se entrega al clasificador.</summary>
internal sealed record FormDocumentCandidate(StructuredDocumentCandidate Model, FormReading Reading, bool AppOnly, bool PublishedWithoutNumber)
{
    internal string? Icon { get; init; }
}

internal sealed record FormDocumentCheckedValue(Guid FieldId, FormFixedValidationStatus Status, StructuredCapturedValue? Value)
{
    public override string ToString() => nameof(FormDocumentCheckedValue);
}

internal sealed record FormDocumentSheetValueRow(int SourceRow, IReadOnlyList<FormDocumentCheckedValue> Values)
{
    public override string ToString() => nameof(FormDocumentSheetValueRow);
}
