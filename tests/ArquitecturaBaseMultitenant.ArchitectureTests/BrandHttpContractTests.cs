using System.Text.Json;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Que el contrato de la marca diga qué color falló y cómo se escribe cada uno: con eso la pantalla marca el campo.</summary>
public sealed class BrandHttpContractTests
{
    private const string Colors = "OrganizationBrandColorsResponse";
    private const string ColorsInput = "BrandColorsHttpInput";

    [Fact]
    public void A_rejected_value_names_its_own_field()
    {
        using var contract = LoadContract();
        var fields = contract.RootElement.GetProperty("paths").GetProperty("/api/organization/brand").GetProperty("put")
            .GetProperty("x-error-codes").EnumerateArray()
            .ToLookup(error => error.GetProperty("code").GetString(), error => error.GetProperty("field").GetString());

        Assert.Equal("colors.{piece}", Assert.Single(fields["Branding.Brand.ColorInvalid"]));
        Assert.Equal("font", Assert.Single(fields["Branding.Brand.FontUnknown"]));
    }

    [Theory]
    [InlineData(Colors)]
    [InlineData(ColorsInput)]
    public void The_colors_say_their_format_and_what_null_means(string schema)
    {
        using var contract = LoadContract();
        var colors = Schema(contract, schema);

        Assert.True(colors.TryGetProperty("description", out var description), $"{schema} no describe sus colores.");
        Assert.Contains("#RRGGBB", description.GetString(), StringComparison.Ordinal);
        Assert.Contains("null", description.GetString(), StringComparison.Ordinal);
        Assert.Contains("«Automático»", description.GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void What_is_read_and_what_is_sent_have_the_same_pieces()
    {
        using var contract = LoadContract();

        Assert.Equal(Pieces(contract, Colors), Pieces(contract, ColorsInput));
    }

    private static string[] Pieces(JsonDocument contract, string schema) =>
        [.. Schema(contract, schema).GetProperty("properties").EnumerateObject().Select(piece => piece.Name)];

    private static JsonElement Schema(JsonDocument contract, string schema) =>
        contract.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(schema);

    private static JsonDocument LoadContract() => JsonDocument.Parse(
        File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json")));
}
