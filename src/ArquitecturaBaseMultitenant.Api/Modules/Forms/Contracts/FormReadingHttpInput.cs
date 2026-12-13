using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

public sealed record FormReadingHttpInput(string? Recognition, IReadOnlyList<FormReadingFieldHttpInput>? Fields,
    IReadOnlyList<Guid>? DuplicateFieldIds, Guid? AttachmentFieldId)
{
    internal FormReading ToReading() => new(Recognition ?? "", false,
        [.. (Fields ?? []).Select(field => field is null ? null! : new FormReadingField(field.FieldId, field.Data ?? "",
            field.Validations ?? [], field.CatalogMatch is { } match ? new FormReadingCatalog(match.CatalogId, match.CatalogFieldId) : null))],
        DuplicateFieldIds ?? [], AttachmentFieldId);

    public override string ToString() => nameof(FormReadingHttpInput);
}

public sealed record FormReadingFieldHttpInput(Guid FieldId, string? Data, IReadOnlyList<FormFixedValidation>? Validations,
    FormReadingCatalogMatch? CatalogMatch)
{
    public override string ToString() => nameof(FormReadingFieldHttpInput);
}
