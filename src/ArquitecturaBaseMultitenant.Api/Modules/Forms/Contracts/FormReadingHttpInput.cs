using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

public sealed record FormReadingHttpInput(string? Recognition, IReadOnlyList<FormReadingFieldHttpInput>? Fields,
    IReadOnlyList<Guid>? DuplicateFieldIds, Guid? AttachmentFieldId)
{
    public override string ToString() => nameof(FormReadingHttpInput);
}

public sealed record FormReadingFieldHttpInput(Guid FieldId, string? Data, IReadOnlyList<FormFixedValidation>? Validations,
    FormReadingCatalogMatch? CatalogMatch)
{
    public override string ToString() => nameof(FormReadingFieldHttpInput);
}
