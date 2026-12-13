using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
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

    public RecorridoDocumentReader(IHostEnvironment environment)
    {
        if (!environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("The document interpreter is isolated to Testing.");
    }

    public async Task<Result<StructuredDocumentClassification>> ClassifyAsync(StructuredDocumentInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (input.Content is not StructuredDocumentBinary { MediaType: "application/pdf" } pdf)
            throw new InvalidOperationException("The E25 fixture expects a staged PDF.");
        if (input.BeforeProviderAttempt is not { } before || !await before(ct))
            throw new InvalidOperationException("The E25 fixture could not authorize the classification.");
        using var document = PdfReader.Open(pdf.Content, PdfDocumentOpenMode.Import);
        if (document.Info.Title == UnknownTitle)
            return new StructuredDocumentClassification([], UnknownTitle, "Actas sin formato");
        if (document.Info.Title != ReceiptTitle)
            throw new InvalidOperationException("Unknown synthetic E25 document.");
        var candidate = input.Candidates.Single(candidate => candidate.Name.StartsWith("Comprobante del recorrido E25", StringComparison.Ordinal));
        return new StructuredDocumentClassification([candidate.DefinitionId], ReceiptText, "Comprobantes");
    }

    public async Task<Result<StructuredDocumentExtraction>> ExtractAsync(StructuredDocumentInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (input.Content is not StructuredDocumentText { Text: ReceiptText })
            throw new InvalidOperationException("The E25 fixture expects the receipt classification.");
        if (input.BeforeProviderAttempt is not { } before || !await before(ct))
            throw new InvalidOperationException("The E25 fixture could not authorize the extraction.");
        var question = input.Candidates.Single().Questions.Single(field => field.Label == "Código de operación");
        var value = new StructuredCapturedValue(question.FieldId, Text: "E25-7341");
        return new StructuredDocumentExtraction([new(value)]);
    }

    public Task<Result<StructuredDocumentSheetMap>> MapSheetAsync(StructuredDocumentInput input, CancellationToken ct) =>
        throw new InvalidOperationException("This fixture reads the spreadsheet through Forms authoring, not the document inbox.");
}
