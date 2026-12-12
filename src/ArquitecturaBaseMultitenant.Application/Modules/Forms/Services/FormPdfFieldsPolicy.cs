using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormPdfFieldsPolicy
{
    public static IReadOnlyList<(string? Title, IReadOnlyList<FormDraftQuestion> Questions)> Sections(
        FormPdfDesign design, IReadOnlyList<FormDraftQuestion> questions)
    {
        var root = questions.Where(question => question.RowsOf is null).ToArray();
        var byId = root.ToDictionary(question => question.FieldId);
        return [.. design.Sections.Select(section => (section.Title,
            (IReadOnlyList<FormDraftQuestion>)[.. section.FieldIds.Where(byId.ContainsKey).Select(id => byId[id])]))];
    }

    public static FormPdfField Location(string label, decimal latitude, decimal longitude, decimal? accuracy,
        DisplayFormatter formatter, DisplayFormatContext culture)
    {
        var point = FormCatalogValueText.Number(latitude) + ", " + FormCatalogValueText.Number(longitude);
        var value = accuracy is { } meters ? point + " ± " + formatter.FormatDecimal(meters, 0, culture) + " m" : point;
        var query = FormCatalogValueText.Number(latitude) + "," + FormCatalogValueText.Number(longitude);
        var address = new Uri("https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString(query));
        return new FormPdfField(label, [value], Link: new FormPdfLink(address, FormsTexts.Get("Pdf.Map", culture.Profile)));
    }

    public static string FileName(string title) => FileNamePolicy.ForDownload(title, FileMediaTypes.Pdf, "form");
}
