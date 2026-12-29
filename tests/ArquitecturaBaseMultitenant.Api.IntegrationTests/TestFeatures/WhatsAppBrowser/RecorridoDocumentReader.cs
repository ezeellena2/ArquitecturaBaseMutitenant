using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Hosting;
using PdfSharp.Pdf.IO;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;

/// <summary>Sólo reemplaza la interpretación del proveedor. Producción recibe, lee, confirma y conserva el original.</summary>
public sealed class RecorridoDocumentReader : IStructuredDocumentReader
{
    public const string ReceiptTitle = "E25 Comprobante del recorrido";
    public const string UnknownTitle = "E25 Documento sin clasificar";
    private const string ReceiptText = "Comprobante de la operación E25-7341";
    private const string PhotoForm = "Comprobante del recorrido E25 FTR";
    private const string PhotoText = "Operación FTR-7341";

    public RecorridoDocumentReader(IHostEnvironment environment)
    {
        if (!environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("The document interpreter is isolated to Testing.");
    }

    public async Task<Result<StructuredDocumentClassification>> ClassifyAsync(StructuredDocumentInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (input.Content is not StructuredDocumentBinary { MediaType: FileMediaTypes.Pdf or FileMediaTypes.Png } file)
            throw new InvalidOperationException("The fixture expects a staged receipt or PDF.");
        if (input.BeforeProviderAttempt is not { } before || !await before(ct))
            throw new InvalidOperationException("The fixture could not authorize the classification.");
        if (file.MediaType == FileMediaTypes.Png)
        {
            if (!await RecorridoWhatsAppMediaClient.IsReceiptPhotoAsync(file.Content, ct))
                throw new InvalidOperationException("Unknown synthetic receipt image.");
            var photo = input.Candidates.Single(item => item.Name == PhotoForm);
            _ = PhotoQuestion(photo);
            return new StructuredDocumentClassification([photo.DefinitionId], PhotoText, "Comprobantes");
        }
        using var document = PdfReader.Open(file.Content, PdfDocumentOpenMode.Import);
        if (document.Info.Title == UnknownTitle)
            return new StructuredDocumentClassification([], UnknownTitle, "Actas sin formato");
        if (document.Info.Title != ReceiptTitle)
            throw new InvalidOperationException("Unknown synthetic E25 document.");
        var candidate = input.Candidates.Single(IsPdfForm);
        return new StructuredDocumentClassification([candidate.DefinitionId], ReceiptText, "Comprobantes");
    }

    public async Task<Result<StructuredDocumentExtraction>> ExtractAsync(StructuredDocumentInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (input.Content is not StructuredDocumentText { Text: ReceiptText or PhotoText } source)
            throw new InvalidOperationException("The fixture expects the receipt classification.");
        if (input.BeforeProviderAttempt is not { } before || !await before(ct))
            throw new InvalidOperationException("The fixture could not authorize the extraction.");
        var chosen = input.Candidates.Single();
        var photo = source.Text == PhotoText;
        var question = photo ? PhotoQuestion(chosen)
            : IsPdfForm(chosen) ? chosen.Questions.Single(field => field.Label == "Código de operación")
            : throw new InvalidOperationException("The PDF requires its own form.");
        var value = new StructuredCapturedValue(question.FieldId, Text: photo ? "FTR-7341" : "E25-7341");
        return new StructuredDocumentExtraction([new(value)]);
    }

    private static bool IsPdfForm(StructuredDocumentCandidate candidate) =>
        candidate.Name != PhotoForm && candidate.Name.StartsWith("Comprobante del recorrido E25", StringComparison.Ordinal);

    private static StructuredDocumentQuestion PhotoQuestion(StructuredDocumentCandidate candidate) =>
        candidate is { Name: PhotoForm, Questions: [{ Type: StructuredQuestionType.ShortText, Label: "Código de operación", Data: "operationNumber" } field] }
            ? field : throw new InvalidOperationException("The photo requires its own operation number field.");

    public Task<Result<StructuredDocumentSheetMap>> MapSheetAsync(StructuredDocumentInput input, CancellationToken ct) =>
        throw new InvalidOperationException("This fixture reads the spreadsheet through Forms authoring, not the document inbox.");
}
