using System.Reflection;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Toda interacción con librerías de planillas (<c>ClosedXML.Excel.*</c> y <c>DocumentFormat.OpenXml.Spreadsheet.*</c> /
/// <c>SpreadsheetDocument</c>) vive encapsulada en <c>Infrastructure.Spreadsheets</c>. Los módulos no abren libros ni manipulan
/// celdas directo: usan las piezas tabulares comunes.
/// </summary>
public sealed class SpreadsheetLibraryBoundaryTests
{
    private const string ClosedXmlPrefix = "ClosedXML.Excel.";
    private const string OpenXmlSpreadsheetPrefix = "DocumentFormat.OpenXml.Spreadsheet.";
    private const string OpenXmlSpreadsheetDocument = "DocumentFormat.OpenXml.Packaging.SpreadsheetDocument";
    private const string AllowedNamespacePrefix = "ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets.";

    private static readonly Assembly[] ProductionAssemblies =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Domain"),
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    [Fact]
    public void ClosedXml_is_only_used_inside_Infrastructure_Spreadsheets()
    {
        var uses = ProductionAssemblies.SelectMany(CallSites.TypeUses).ToArray();
        // Confirma que el escaneo de IL sí detecta ClosedXML dentro del paquete permitido (no pasa por omisión).
        Assert.Contains(uses, use => use.Owner == "ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets.TabularSpreadsheet"
            && use.Type == "ClosedXML.Excel.XLWorkbook");

        var violations = FindViolations(uses);
        Assert.True(violations.Length == 0, "Usos de ClosedXML u OpenXML Spreadsheet fuera de Infrastructure.Spreadsheets:"
            + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Detector_rejects_ClosedXml_use_outside_Infrastructure_Spreadsheets()
    {
        CallSites.TypeUse[] sample =
        [
            new("ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets.TabularSpreadsheet", "ClosedXML.Excel.XLWorkbook"),
            new("ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets.SpreadsheetCellText", "ClosedXML.Excel.IXLCell"),
            new("ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets.StreamingWorkbookWriter", "DocumentFormat.OpenXml.Spreadsheet.Cell"),
            new("ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.FormCatalogSpreadsheet", "ClosedXML.Excel.XLWorkbook"),
            new("ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.FormRecordSpreadsheet", "DocumentFormat.OpenXml.Spreadsheet.Cell"),
            new("ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.FormDocumentTextExtractor", "DocumentFormat.OpenXml.Wordprocessing.Paragraph"),
            new("ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppContactSpreadsheet", "ClosedXML.Excel.IXLCell"),
        ];

        string[] expected =
        [
            "ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.FormCatalogSpreadsheet -> ClosedXML.Excel.XLWorkbook",
            "ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.FormRecordSpreadsheet -> DocumentFormat.OpenXml.Spreadsheet.Cell",
            "ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.WhatsAppContactSpreadsheet -> ClosedXML.Excel.IXLCell",
        ];
        Assert.Equal(expected, FindViolations(sample));
    }

    private static bool IsSpreadsheetLibraryType(string type) =>
        type.StartsWith(ClosedXmlPrefix, StringComparison.Ordinal)
        || type.StartsWith(OpenXmlSpreadsheetPrefix, StringComparison.Ordinal)
        || type == OpenXmlSpreadsheetDocument;

    private static string[] FindViolations(IEnumerable<CallSites.TypeUse> uses) =>
        [.. uses
            .Where(use => IsSpreadsheetLibraryType(use.Type)
                && !use.Owner.StartsWith(AllowedNamespacePrefix, StringComparison.Ordinal))
            .Select(use => $"{use.Owner} -> {use.Type}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
}
