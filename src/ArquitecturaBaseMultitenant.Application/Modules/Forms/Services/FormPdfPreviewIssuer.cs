using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Arma el PDF de ejemplo de un diseño sin guardar nada.</summary>
internal sealed class FormPdfPreviewIssuer(IFormPdfRenderer renderer, OrganizationLetterheadBuilder organizations,
    ITenantSettingsReader settings, DisplayFormatter formatter, TimeProvider clock)
{
    public async Task<StoredFileResponse> IssueAsync(FormPdfDesign design, IReadOnlyList<FormDraftQuestion> questions, CancellationToken ct)
    {
        var organization = await organizations.BuildAsync(ct);
        var preferences = await settings.FindCurrentAsync(ct)
            ?? throw new InvalidOperationException("A form requires an organization.");
        var culture = await formatter.CreateForCurrentCultureAsync(preferences.DefaultTimeZoneId, ct);
        var sections = FormPdfFieldsPolicy.Sections(design, questions);
        var sample = FormsTexts.Get("Pdf.Example", culture.Profile);
        var example = new FormPdfContent(design.Name, sample + " · " + formatter.FormatInstant(clock.GetUtcNow().UtcDateTime, culture),
            FormPdfDesignPolicy.WithBrandColor(design, organization), design.IncludeOrganizationHeader ? organization : null,
            [.. sections.Select(section => new FormPdfContentSection(section.Title, [.. section.Questions
                .Select(question => Field(question, questions, sample, culture))]))],
            design.IncludeApprover ? DisplayFormatter.FormatResource(FormsTexts.Get("Pdf.ApprovedBy", culture.Profile), culture.Profile, sample) : null);
        return new StoredFileResponse(renderer.Render(example, ct), FileMediaTypes.Pdf,
            FormPdfFieldsPolicy.FileName(design.Name), StoredFileDelivery.Inline);
    }

    private FormPdfField Field(FormDraftQuestion question, IReadOnlyList<FormDraftQuestion> questions, string sample, DisplayFormatContext culture)
    {
        if (question.Type == FormQuestionType.Rows)
        {
            var children = questions.Where(child => child.RowsOf == question.FieldId).ToArray();
            var headings = new[] { FormsTexts.Get("RecordExport.Header.Item", culture.Profile) }.Concat(children.Select(child => child.Label)).ToArray();
            var table = new FormPdfTable(headings,
                [[formatter.FormatDecimal(1, 0, culture), .. children.Select(_ => sample)],
                 [formatter.FormatDecimal(2, 0, culture), .. children.Select(_ => sample)]]);
            return new FormPdfField(question.Label, [], table);
        }
        if (question.Type == FormQuestionType.Location)
            return FormPdfFieldsPolicy.Location(question.Label, -34.603722m, -58.381592m, 15m, formatter, culture);
        return new FormPdfField(question.Label, [sample]);
    }
}
