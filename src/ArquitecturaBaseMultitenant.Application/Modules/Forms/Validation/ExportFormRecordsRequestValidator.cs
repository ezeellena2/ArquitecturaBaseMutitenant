using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>
/// Qué columnas lleva el Excel de las respuestas (E15, B8): un valor conocido y, con <c>Visible</c>, hasta
/// <see cref="FormLimits.MaxVisibleColumnKeys"/> claves de «Columnas», las que entran en una hoja.
/// Los filtros y el orden se validan aparte, con el validador de la planilla, así sus errores tienen las mismas claves.
/// </summary>
internal sealed class ExportFormRecordsRequestValidator : AbstractValidator<ExportFormRecordsRequest>
{
    // Una clave de columna es «field:<id>:<clave del campo>»: 200 caracteres sobran.
    private const int MaxColumnKeyLength = 200;

    public ExportFormRecordsRequestValidator()
    {
        RuleFor(request => request.Columns)
            .IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.RowsPer)
            .Must(value => value is null or ExportFormRecordsRequest.ItemRows or ExportFormRecordsRequest.RecordRows)
            .WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.VisibleKeys)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .When(request => request.Columns == FormRecordExportColumns.Visible);
        RuleFor(request => request.VisibleKeys)
            .Must(keys => keys is null || (keys.Count <= FormLimits.MaxVisibleColumnKeys
                && keys.All(key => !string.IsNullOrWhiteSpace(key) && key.Length <= MaxColumnKeyLength)))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}
