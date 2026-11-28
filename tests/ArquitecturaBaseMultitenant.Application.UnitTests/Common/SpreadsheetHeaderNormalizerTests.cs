using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Common;

/// <summary>
/// Pruebas de <see cref="SpreadsheetHeaderNormalizer"/>: plegado de diacríticos, colapso de espacios repetidos y carga
/// de encabezados para todas las culturas habilitadas.
/// </summary>
public sealed class SpreadsheetHeaderNormalizerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("  Código  ", "codigo")]
    [InlineData("Acepta   promociones", "acepta promociones")]
    [InlineData("Tele\u0301fono\t\nprincipal", "telefono principal")]
    [InlineData(null, "")]
    public void Normalize_folds_diacritics_lowercases_and_collapses_whitespace(string? input, string expected) =>
        Assert.Equal(expected, SpreadsheetHeaderNormalizer.Normalize(input));

    [Fact]
    public async Task LoadWordsAsync_collects_normalized_headers_for_all_enabled_cultures()
    {
        var words = await SpreadsheetHeaderNormalizer.LoadWordsAsync(
            new JsonReferenceDataCatalog(),
            ["Code", "Text"],
            (key, profile) => FormsTexts.Get("CatalogImport.Header." + key, profile),
            Ct);

        Assert.Contains("codigo", words["Code"]);
        Assert.Contains("code", words["Code"]);
        Assert.Contains("texto", words["Text"]);
        Assert.Contains("text", words["Text"]);
    }
}
