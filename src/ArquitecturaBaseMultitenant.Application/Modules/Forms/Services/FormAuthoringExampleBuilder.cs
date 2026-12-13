using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Prepara el adjunto propio del turno y valida la muestra y la plantilla propuestas después de leerlo.</summary>
internal sealed class FormAuthoringExampleBuilder(IFormDocumentTextExtractor extractor, FormSettingsResolver settings,
    FormDocumentAuthoringLibraryResolver templates)
{
    internal async Task<Result<StructuredAuthoringPreparedExample>> PrepareAsync(string mediaType, Stream content,
        bool canReadTemplates, CancellationToken ct)
    {
        if (!StructuredAuthoringExampleMedia.Supports(mediaType))
            return FormDocumentErrors.ReadingUnavailable;
        var maxPages = mediaType == FileMediaTypes.Pdf ? (await settings.EffectiveDocumentLimitsAsync(ct)).PdfPages : 0;
        var document = await extractor.PrepareAsync(content, mediaType, fromWhatsApp: false, maxPages, ct);
        if (document.UnreadReason is not null || mediaType == FileMediaTypes.WordOpenXml && string.IsNullOrWhiteSpace(document.Text))
            return FormDocumentErrors.ReadingUnavailable;
        return new StructuredAuthoringPreparedExample(document.Text, canReadTemplates ? await templates.ListAsync(ct) : []);
    }

    internal async Task<Result<StructuredAuthoringDraft>> EnrichAsync(StructuredAuthoringDraft draft, JsonElement arguments,
        StructuredAuthoringExampleOffer offer,
        bool canReadTemplates, CancellationToken ct)
    {
        if (FormAuthoringJson.Read<FormAuthoringFormContent>(draft.Content) is not { Reading: not null } preview)
            return FormProposalErrors.Invalid("reading");
        var parsed = FormAuthoringJson.Parse<ExampleArguments>(arguments, "samples");
        if (parsed.IsFailure) return parsed.Error;
        var inputs = FormAuthoringJson.Read<CreateFormRequest>(draft.Draft)?.Questions;
        var samples = FormDocumentAuthoringSamplePolicy.Project(preview, inputs, parsed.Value.Samples);
        var similar = canReadTemplates ? await templates.FindAsync(offer.TemplateIds, parsed.Value.SimilarTemplateId, ct) : null;
        return draft with
        {
            ExampleAttachmentId = offer.AttachmentId,
            ExamplePreview = FormAuthoringJson.Write(new FormAuthoringExamplePreview(samples, similar)),
        };
    }

    private sealed record ExampleArguments(Guid? SimilarTemplateId, IReadOnlyList<StructuredCapturedValue>? Samples);
}
