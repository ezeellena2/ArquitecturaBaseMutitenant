using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Common;

/// <summary>
/// Pruebas de <see cref="IdentifierNormalizer"/> y sus consumidores de dominio (<see cref="WhatsAppTemplateBase"/>,
/// <see cref="FormCatalogField"/>, <see cref="Role"/>, <see cref="FormCatalogItem"/> y <see cref="WhatsAppTeamBase"/>),
/// incluyendo equivalencia Unicode <c>FormD</c> vs <c>FormC</c>.
/// </summary>
public sealed class IdentifierNormalizerTests
{
    [Theory]
    [InlineData("  Código Postal — 2026! ", '_', "codigo_postal_2026")]
    [InlineData("Ñandú & Café", '_', "nandu_cafe")]
    [InlineData("  Mi Organización  S.A. ", '-', "mi-organizacion-s-a")]
    [InlineData("---!!!---", '-', "")]
    [InlineData("   ", '_', "")]
    public void ToAsciiIdentifier_normalizes_diacritics_case_and_separators(string input, char separator, string expected) =>
        Assert.Equal(expected, IdentifierNormalizer.ToAsciiIdentifier(input, separator));

    [Fact]
    public void Domain_consumers_delegate_identifier_generation_consistently()
    {
        Assert.Equal("aviso_de_envio_2", WhatsAppTemplateBase.ToMetaName("  Aviso de Envío #2 "));
        Assert.Null(WhatsAppTemplateBase.ToMetaName("!!!"));
        Assert.Equal("plazo_de_pago", FormCatalogField.KeyFromName("Plazo de pago"));
        Assert.Equal("campo_2026_ventas", FormCatalogField.KeyFromName("2026 · Ventas"));
        Assert.Equal("campo", FormCatalogField.KeyFromName("!!!"));
    }

    [Fact]
    public void NormalizeKey_matches_FormD_and_FormC_identically_across_roles_codes_and_teams()
    {
        const string formC = "  Atenci\u00F3n  ";
        const string formD = "Atencio\u0301n";

        var expected = IdentifierNormalizer.NormalizeKey(formC);
        Assert.Equal(expected, IdentifierNormalizer.NormalizeKey(formD));
        Assert.Equal(expected, Role.NormalizeName(formC));
        Assert.Equal(expected, Role.NormalizeName(formD));
        Assert.Equal(expected, FormCatalogItem.NormalizeCode(formC));
        Assert.Equal(expected, FormCatalogItem.NormalizeCode(formD));
        Assert.Equal(expected, WhatsAppTeamBase.Normalize(formC));
        Assert.Equal(expected, WhatsAppTeamBase.Normalize(formD));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void NormalizeKey_rejects_blank_values(string blank)
    {
        Assert.Throws<ArgumentException>(() => IdentifierNormalizer.NormalizeKey(blank));
        Assert.Throws<ArgumentException>(() => WhatsAppTeamBase.Normalize(blank));
    }

    [Theory]
    [InlineData("  Ventas   Sur  ", "Ventas Sur")]
    [InlineData("Grupo\t\tDelta\u00A0\u00A0S.A.", "Grupo Delta S.A.")]
    [InlineData("   ", "")]
    public void CollapseWhitespace_trims_and_collapses_internal_whitespace_runs(string input, string expected) =>
        Assert.Equal(expected, IdentifierNormalizer.CollapseWhitespace(input));

    [Fact]
    public void Role_normalize_name_treats_repeated_spaces_as_the_same_role() =>
        Assert.Equal(Role.NormalizeName("Ventas Sur"), Role.NormalizeName("  Ventas   Sur  "));

    [Theory]
    [InlineData("  Código   postal  ", true, "codigo postal")]
    [InlineData("  Código   postal  ", false, "codigo   postal")]
    [InlineData("Atencio\u0301n", true, "atencion")]
    [InlineData(null, true, "")]
    [InlineData("", true, "")]
    public void FoldDiacritics_strips_marks_lowercases_and_optionally_collapses_whitespace(
        string? input, bool collapseWhitespace, string expected) =>
        Assert.Equal(expected, IdentifierNormalizer.FoldDiacritics(input, collapseWhitespace));
}
