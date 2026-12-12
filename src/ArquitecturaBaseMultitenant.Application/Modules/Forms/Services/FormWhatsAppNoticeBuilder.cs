using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormWhatsAppNoticeBuilder(IFormRecordDocumentRepository documents, FormRuleMessageBuilder messages,
    DisplayFormatter formatter, IOptions<FormsOptions> options)
{
    internal async Task<FormWhatsAppNoticeContent?> BuildAsync(FormActionContext context, string cultureCode, string timeZoneId,
        CancellationToken ct)
    {
        var culture = await formatter.CreateAsync(cultureCode, timeZoneId, ct);
        if (await messages.BuildAsync(context, culture, ct) is not { } message) return null;

        var action = context.Action;
        StructuredActionDocument? document = null;
        if (FormRulesPolicy.AttachesPdf(action))
        {
            if (!options.Value.EnableDocumentNotices
                || await documents.FindAttachmentAsync(context.Execution, culture.Profile.TranslationOrder, ct) is not { } selected)
                return FormWhatsAppNoticeContent.Invalid(message.FormName, FormActionRetryGuard.NoPdfCode);
            document = new(selected.FileId, FormPdfFieldsPolicy.FileName(message.DisplayNumber), selected.LocationAccountId);
        }

        var hasLocation = message.UsesLocation(action.Text);
        if (hasLocation && !options.Value.EnableDocumentNotices) return FormWhatsAppNoticeContent.Invalid(message.FormName, "NoAnswer");
        var location = hasLocation ? new StructuredActionLocation(context.Record.Id, context.Record.LocationAccountId) : null;
        var text = message.Render(action.Text ?? string.Empty);
        if (string.IsNullOrWhiteSpace(text) && document is not null) text = message.DisplayNumber;
        var template = action.Template is { } selectedTemplate
            ? new StructuredActionTemplateInput(selectedTemplate.TemplateId, [.. selectedTemplate.Variables.Select(message.Render)]) : null;
        return new(message.FormName, text, template, document, location) { RecordId = context.Record.Id };
    }
}

internal sealed record FormWhatsAppNoticeContent(string FormName, string Text, StructuredActionTemplateInput? Template,
    StructuredActionDocument? Document, StructuredActionLocation? Location, string? Failure = null)
{
    internal static FormWhatsAppNoticeContent Invalid(string formName, string code) => new(formName, string.Empty, null, null, null, code);

    /// <summary>La respuesta del aviso: el canal no lo manda si se anuló o se corrigió mientras esperaba.</summary>
    internal Guid? RecordId { get; init; }

    internal StructuredActionMessage Address(Guid key, StructuredRecipient recipient, Guid? organizationRoleId) =>
        new(key, recipient, Text, Template, Document, Location, new StructuredActionNotice(FormName), organizationRoleId, RecordId);

    public override string ToString() => nameof(FormWhatsAppNoticeContent);
}
