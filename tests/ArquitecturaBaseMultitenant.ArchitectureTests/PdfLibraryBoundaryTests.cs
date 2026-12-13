using System.Reflection;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class PdfLibraryBoundaryTests
{
    private const string Prefix = "ArquitecturaBaseMultitenant.Infrastructure.";
    private const string Common = Prefix + "Pdf.";
    private const string Assistant = Prefix + "Modules.Assistant.Export.AssistantExportRenderer";
    private const string Forms = Prefix + "Modules.Forms.FormPdfRenderer";
    private const string Inspection = Prefix + "Files.FileDocumentInspection";
    private const string InspectionWorker = Prefix + "Files.PdfInspectionWorker";
    private const string DocumentModel = "MigraDoc.DocumentObjectModel.";
    private const string Renderer = "MigraDoc.Rendering.PdfDocumentRenderer";

    private static readonly Assembly[] ProductionAssemblies =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Domain"),
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    [Fact]
    public void Native_PDF_rendering_lives_in_the_shared_piece_and_module_adapters_only_compose_the_document()
    {
        var uses = ProductionAssemblies.SelectMany(CallSites.TypeUses).ToArray();
        Assert.Contains(uses, use => use.Owner == Common + "PdfRenderer" && use.Type == Renderer);
        Assert.Contains(uses, use => use.Owner == Assistant && use.Type.StartsWith(DocumentModel, StringComparison.Ordinal));
        Assert.Contains(uses, use => use.Owner == Forms && use.Type.StartsWith(DocumentModel, StringComparison.Ordinal));
        var violations = Unauthorized(uses);
        Assert.True(violations.Length == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void A_module_cannot_render_its_own_PDF_or_open_the_native_document_model_from_other_classes()
    {
        CallSites.TypeUse[] example =
        [
            new(Common + "PdfRenderer", Renderer),
            new(Forms, Renderer),
            new(Assistant, DocumentModel + "Section"),
            new(Prefix + "Modules.Forms.OtherExporter", DocumentModel + "Section"),
        ];

        Assert.Equal([Forms + " -> " + Renderer, Prefix + "Modules.Forms.OtherExporter -> " + DocumentModel + "Section"],
            Unauthorized(example));
    }

    [Fact]
    public void Only_the_isolated_worker_calls_the_incoming_PDF_parser()
    {
        var calls = ProductionAssemblies.SelectMany(CallSites.Calls)
            .Where(call => call.DeclaringType == Inspection && call.Method == "InspectPdf")
            .Select(call => call.Owner).Distinct(StringComparer.Ordinal);
        Assert.Equal([InspectionWorker], calls);
    }

    private static string[] Unauthorized(IEnumerable<CallSites.TypeUse> uses) =>
        [.. uses.Where(use => (use.Type.StartsWith("MigraDoc.", StringComparison.Ordinal) || use.Type.StartsWith("PdfSharp.", StringComparison.Ordinal))
                && !use.Owner.StartsWith(Common, StringComparison.Ordinal)
                && !(use.Type.StartsWith(DocumentModel, StringComparison.Ordinal) && IsDocumentAdapter(use.Owner))
                && !IsIncomingFileInspection(use))
            .Select(use => use.Owner + " -> " + use.Type).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    private static bool IsDocumentAdapter(string owner) =>
        owner == Assistant || owner == Forms || owner.StartsWith(Assistant + "+", StringComparison.Ordinal)
        || owner.StartsWith(Forms + "+", StringComparison.Ordinal);

    private static bool IsIncomingFileInspection(CallSites.TypeUse use) =>
        (use.Owner == Inspection || use.Owner.StartsWith(Inspection + "+", StringComparison.Ordinal))
        && use.Type.StartsWith("PdfSharp.Pdf.", StringComparison.Ordinal);
}
