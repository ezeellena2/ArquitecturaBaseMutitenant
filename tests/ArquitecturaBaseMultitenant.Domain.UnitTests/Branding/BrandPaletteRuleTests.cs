using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Branding;

/// <summary>Comprueba la regla de colores, el formato de códigos hexadecimales y el catálogo cerrado de letras de Marca.</summary>
public sealed class BrandPaletteRuleTests
{
    private static readonly Dictionary<string, BrandColor> FallbackTokens = new(StringComparer.Ordinal)
    {
        ["--marca-t"] = ParseColor("#E5F0EF"),
        ["--fila-hover"] = ParseColor("#EDF5F4"),
        ["--fila-alterna"] = ParseColor("#F9FBFE"),
        ["--cab"] = ParseColor("#EDF2F9"),
        ["--cab-acento"] = ParseColor("#00695E"),
    };

    private static readonly BrandColor[] ExtremeColors =
    [
        ParseColor("#FFFFFF"),
        ParseColor("#000000"),
        ParseColor("#808080"),
        ParseColor("#FFD400"),
    ];

    [Theory]
    [InlineData("#1d5fbf", "#1D5FBF", 0x1D, 0x5F, 0xBF)]
    [InlineData("#00695E", "#00695E", 0x00, 0x69, 0x5E)]
    [InlineData("#000000", "#000000", 0x00, 0x00, 0x00)]
    [InlineData("#ffffff", "#FFFFFF", 0xFF, 0xFF, 0xFF)]
    public void BrandColor_normalizes_valid_hex_to_uppercase_and_extracts_channels(
        string input,
        string expected,
        byte red,
        byte green,
        byte blue)
    {
        var result = BrandColor.Create(input);

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value.Value);
        Assert.Equal(red, result.Value.Red);
        Assert.Equal(green, result.Value.Green);
        Assert.Equal(blue, result.Value.Blue);
        Assert.Equal(BrandColor.FromRgb(red, green, blue), result.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#123")]
    [InlineData("#1234567")]
    [InlineData("1D5FBF")]
    [InlineData("azul")]
    [InlineData("#GGGGGG")]
    [InlineData("#1D5FBG")]
    [InlineData(" #1D5FBF")]
    [InlineData("#1D5FBF ")]
    public void BrandColor_rejects_invalid_values(string? input)
    {
        var result = BrandColor.Create(input);

        Assert.True(result.IsFailure);
        Assert.Equal(BrandErrors.ColorInvalid, result.Error);
    }

    [Fact]
    public void BrandFont_accepts_all_seven_known_keys_and_rejects_unknown_ones()
    {
        Assert.Equal(7, BrandFont.AllKeys.Count);
        Assert.Equal(BrandFont.InterKey, BrandFont.Default.Key);

        foreach (var key in BrandFont.AllKeys)
        {
            var created = BrandFont.Create(key);
            Assert.True(created.IsSuccess);
            Assert.Equal(key, created.Value.Key);
            Assert.Equal(created.Value, BrandFont.ResolveOrDefault(key));
        }

        foreach (var unknown in new[] { null, "", "Inter", "comic-sans", "roboto", " inter " })
        {
            var failed = BrandFont.Create(unknown);
            Assert.True(failed.IsFailure);
            Assert.Equal(BrandErrors.FontUnknown, failed.Error);
            Assert.Equal(BrandFont.Default, BrandFont.ResolveOrDefault(unknown));
        }
    }

    [Fact]
    public void Derive_matches_all_twenty_contract_cases_exactly()
    {
        using var document = LoadContractDocument();
        var root = document.RootElement;
        var allowedTokens = root.GetProperty("tokens")
            .EnumerateArray()
            .Select(item => item.GetString()!)
            .ToHashSet(StringComparer.Ordinal);
        var cases = root.GetProperty("cases").EnumerateArray().ToArray();

        Assert.Equal(20, cases.Length);

        foreach (var entry in cases)
        {
            var name = entry.GetProperty("name").GetString()!;
            var colors = entry.GetProperty("colors");
            var choices = new BrandColorChoices(
                ReadOptionalColor(colors, "primary"),
                ReadOptionalColor(colors, "menu"),
                ReadOptionalColor(colors, "menuAccent"),
                ReadOptionalColor(colors, "topBar"),
                ReadOptionalColor(colors, "header"),
                ReadOptionalColor(colors, "alternateRow"));

            var actual = BrandPaletteRule.Derive(choices);

            var expectedTokens = entry.GetProperty("tokens")
                .EnumerateObject()
                .ToDictionary(property => property.Name, property => property.Value.GetString()!, StringComparer.Ordinal);
            var actualTokens = actual.Tokens
                .ToDictionary(pair => pair.Key, pair => pair.Value.Value, StringComparer.Ordinal);

            Assert.All(actualTokens.Keys, token => Assert.Contains(token, allowedTokens));
            Assert.Equal(expectedTokens.Count, actualTokens.Count);
            foreach (var (token, expectedValue) in expectedTokens)
            {
                Assert.True(actualTokens.TryGetValue(token, out var actualValue), $"{name}: falta {token}");
                Assert.Equal(expectedValue, actualValue);
            }

            var expectedAdjustments = entry.GetProperty("adjustments")
                .EnumerateArray()
                .Select(item => new BrandAdjustment(
                    item.GetProperty("piece").GetString()!,
                    item.GetProperty("reason").GetString()!,
                    ParseColor(item.GetProperty("chosen").GetString()!),
                    ParseColor(item.GetProperty("used").GetString()!)))
                .ToArray();

            Assert.Equal(expectedAdjustments, actual.Adjustments);
        }
    }

    [Fact]
    public void Derive_satisfies_all_twenty_two_contrast_pairs_across_two_thousand_seeded_random_brands()
    {
        using var document = LoadContractDocument();
        var root = document.RootElement;
        var allowedTokens = root.GetProperty("tokens")
            .EnumerateArray()
            .Select(item => item.GetString()!)
            .ToHashSet(StringComparer.Ordinal);
        var pairs = ReadContrastPairs(root.GetProperty("pairs"));

        Assert.Equal(22, pairs.Length);

        long seed = 20261226;
        double NextRandom()
        {
            seed = (seed * 1103515245L + 12345L) % 2147483648L;
            return seed / 2147483648.0;
        }

        BrandColor NextColor()
        {
            if (NextRandom() < 0.1)
            {
                return ExtremeColors[(int)(NextRandom() * ExtremeColors.Length)];
            }

            return BrandColor.FromRgb(
                (byte)(NextRandom() * 256),
                (byte)(NextRandom() * 256),
                (byte)(NextRandom() * 256));
        }

        BrandColor? MaybeColor() => NextRandom() < 0.6 ? NextColor() : null;

        var comparisons = 0;
        for (var index = 0; index < 2000; index++)
        {
            var choices = new BrandColorChoices(
                MaybeColor(),
                MaybeColor(),
                MaybeColor(),
                MaybeColor(),
                MaybeColor(),
                MaybeColor());

            var palette = BrandPaletteRule.Derive(choices);
            foreach (var token in palette.Tokens.Keys)
            {
                Assert.Contains(token, allowedTokens);
            }

            Assert.True(palette.Adjustments.Count <= 8, $"La marca #{index} devolvió {palette.Adjustments.Count} avisos (tope 8).");
            if (palette.IsDefault)
            {
                continue;
            }

            comparisons += VerifyPairs(palette, pairs, index);
        }

        Assert.True(comparisons > 20000);
    }

    private static int VerifyPairs(BrandPalette palette, ContrastPair[] pairs, int sampleIndex)
    {
        var count = 0;
        foreach (var pair in pairs)
        {
            if (pair.Needs is not null && !palette.Tokens.ContainsKey(pair.Needs))
            {
                continue;
            }

            foreach (var textKey in pair.Texts)
            {
                var foreground = ResolveTokenOrHex(palette.Tokens, textKey)
                    ?? ResolveTokenOrHex(palette.Tokens, pair.OrElse!)!;
                foreach (var backgroundKey in pair.Backgrounds)
                {
                    var background = ResolveTokenOrHex(palette.Tokens, backgroundKey)!;
                    if (pair.WhiteVeil is { } veil)
                    {
                        background = BrandPaletteRule.Mix(background, BrandColor.FromRgb(0xFF, 0xFF, 0xFF), veil);
                    }

                    var measured = BrandPaletteRule.ContrastRatio(foreground, background);
                    count++;
                    Assert.True(
                        measured >= pair.Minimum - 1e-9,
                        FormattableString.Invariant($"Muestra #{sampleIndex}: {textKey} ({foreground}) sobre {backgroundKey} ({background}) dio {measured:F2} < {pair.Minimum:F2}."));
                }
            }
        }

        return count;
    }

    private static BrandColor? ResolveTokenOrHex(IReadOnlyDictionary<string, BrandColor> tokens, string key)
    {
        if (key.StartsWith('#'))
        {
            return ParseColor(key);
        }

        if (tokens.TryGetValue(key, out var derived))
        {
            return derived;
        }

        return FallbackTokens.TryGetValue(key, out var fallback) ? fallback : null;
    }

    private static ContrastPair[] ReadContrastPairs(JsonElement element) =>
        element.EnumerateArray()
            .Select(item => new ContrastPair(
                ReadStringOrArray(item.GetProperty("text")),
                item.GetProperty("over").EnumerateArray().Select(over => over.GetString()!).ToArray(),
                item.GetProperty("min").GetDouble(),
                item.TryGetProperty("needs", out var needs) ? needs.GetString() : null,
                item.TryGetProperty("orElse", out var orElse) ? orElse.GetString() : null,
                item.TryGetProperty("whiteVeil", out var veil) ? veil.GetDouble() : null))
            .ToArray();

    private static string[] ReadStringOrArray(JsonElement element) =>
        element.ValueKind == JsonValueKind.Array
            ? element.EnumerateArray().Select(item => item.GetString()!).ToArray()
            : [element.GetString()!];

    private static BrandColor? ReadOptionalColor(JsonElement element, string propertyName)
    {
        var property = element.GetProperty(propertyName);
        return property.ValueKind == JsonValueKind.Null ? null : ParseColor(property.GetString()!);
    }

    private static BrandColor ParseColor(string hex)
    {
        var result = BrandColor.Create(hex);
        Assert.True(result.IsSuccess, $"Color de prueba inválido: {hex}");
        return result.Value;
    }

    private static JsonDocument LoadContractDocument()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "docs", "contracts", "brand-palette.json");
            if (File.Exists(candidate))
            {
                return JsonDocument.Parse(File.ReadAllText(candidate));
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("No se encontró docs/contracts/brand-palette.json desde el directorio de pruebas.");
    }

    private sealed record ContrastPair(
        string[] Texts,
        string[] Backgrounds,
        double Minimum,
        string? Needs,
        string? OrElse,
        double? WhiteVeil);
}
