using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// E15 · B8: los topes del Excel de las respuestas. «Solo las visibles» acepta todas las columnas que puede mostrar la planilla, que
/// no tiene tope (cada pregunta de catálogo suma una por campo sellado), hasta las que entran en una hoja; y el 409 de «demasiadas
/// respuestas» dice el tope que corta, en cada idioma.
/// </summary>
public sealed class FormRecordExportLimitsTests
{
    [Fact]
    public void Visible_columns_of_a_wide_form_pass_and_only_more_than_a_sheet_holds_fail()
    {
        var validator = new ExportFormRecordsRequestValidator();
        // Cada pregunta, de un catálogo con todos los campos que puede guardar (los activos y los quitados), más las columnas fijas.
        string[] wide =
        [
            "submittedAtUtc", "respondent", "channel", "companies",
            .. Enumerable.Range(0, FormLimits.MaxQuestions).SelectMany(question => Enumerable.Range(0, FormCatalogField.MaxStored)
                .Select(field => $"field:{Guid.NewGuid():D}:campo_{field}").Prepend($"field:{Guid.NewGuid():D}")),
        ];
        Assert.True(wide.Length > 500, "La planilla ancha tiene que pasar las 500 columnas que se aceptaban antes.");
        Assert.True(validator.Validate(Request(wide)).IsValid);

        var tooMany = Enumerable.Range(0, FormLimits.MaxVisibleColumnKeys + 1).Select(index => $"field:{index}").ToArray();
        Assert.False(validator.Validate(Request(tooMany)).IsValid);
    }

    [Fact]
    public void Too_many_records_says_the_limit_that_cuts_in_each_language()
    {
        var spanish = FormLimits.MaxExportRecords.ToString("N0", CultureInfo.GetCultureInfo("es-AR"));
        var english = FormLimits.MaxExportRecords.ToString("N0", CultureInfo.GetCultureInfo("en-US"));

        Assert.Contains($" {spanish} ", Text(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains($" {english} ", Text(CultureInfo.GetCultureInfo("en")), StringComparison.Ordinal);
        Assert.Contains($" {english} ", FormRecordExportErrors.TooMany.Description, StringComparison.Ordinal);
    }

    private static string Text(CultureInfo culture) =>
        FormsTexts.ResourceManager.GetString(FormRecordExportErrors.TooManyCode, culture)
        ?? throw new InvalidOperationException("Falta el texto de Forms.RecordExport.TooMany.");

    private static ExportFormRecordsRequest Request(IReadOnlyList<string> visibleKeys) =>
        new(Filters: null, Sort: null, SortFieldId: null, SortCatalogFieldId: null, FormRecordExportColumns.Visible, visibleKeys);
}
