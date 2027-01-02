using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>El contrato generado distingue entre una propiedad presente con null y un campo opcional de lectura.</summary>
public sealed class FormIconSchemaTests
{
    [Fact]
    public async Task Icon_values_are_required_only_for_the_change_and_its_receipt()
    {
        var path = Path.Combine(ContractExampleRecorder.RepositoryRoot(), "docs", "contracts", "openapi.json");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var request = schemas.GetProperty(nameof(ChangeFormIconHttpRequest));
        var response = schemas.GetProperty(nameof(FormIconResponse));
        Assert.Equal(["expectedIcon", "icon", "version"], Required(request));
        Assert.Equal(["icon", "id", "version"], Required(response));
        foreach (var field in new[] { "icon", "expectedIcon" })
            AssertNullableEmoji(request.GetProperty("properties").GetProperty(field));
        AssertNullableEmoji(response.GetProperty("properties").GetProperty("icon"));
        foreach (var name in new[] { nameof(FormDetailResponse), nameof(FormCatalogResponse), nameof(FormSummaryResponse), nameof(FormCatalogRow) })
        {
            var schema = schemas.GetProperty(name);
            var properties = schema.GetProperty("properties");
            AssertNullableEmoji(properties.GetProperty("icon"));
            Assert.Equal("boolean", properties.GetProperty("iconEditingEnabled").GetProperty("type").GetString());
            Assert.DoesNotContain("icon", Required(schema));
            Assert.DoesNotContain("iconEditingEnabled", Required(schema));
        }

        static string[] Required(JsonElement schema) =>
            [.. schema.GetProperty("required").EnumerateArray().Select(value => value.GetString()!).Order(StringComparer.Ordinal)];

        static void AssertNullableEmoji(JsonElement field)
        {
            Assert.Equal(["null", "string"], field.GetProperty("type").EnumerateArray().Select(t => t.GetString()).Order(StringComparer.Ordinal));
            Assert.Equal(FormIcon.MaxLength, field.GetProperty("maxLength").GetInt32());
        }
    }
}

/// <summary>La ausencia de un valor nunca se interpreta como la intención de quitar el emoji.</summary>
public sealed class FormIconContractTests
{
    [Theory]
    [InlineData("""{"expectedIcon":null,"version":1}""")]
    [InlineData("""{"icon":null,"version":1}""")]
    [InlineData("""{"icon":null,"expectedIcon":null}""")]
    [InlineData("""{"icon":null,"expectedIcon":null,"version":null}""")]
    public void All_three_values_are_required(string json) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ChangeFormIconHttpRequest>(json, JsonSerializerOptions.Web));

    [Fact]
    public void A_removal_is_explicit_in_both_directions()
    {
        var request = JsonSerializer.Deserialize<ChangeFormIconHttpRequest>(
            """{"icon":null,"expectedIcon":"👩🏽‍💻","version":4294967295}""", JsonSerializerOptions.Web)!;
        Assert.Null(request.Icon);
        Assert.Equal("👩🏽‍💻", request.ExpectedIcon);
        Assert.Equal(uint.MaxValue, request.Version);

        var response = new FormIconResponse(Guid.CreateVersion7(), null, 9);
        var value = JsonSerializer.SerializeToElement(response, JsonSerializerOptions.Web);
        Assert.Equal(response.Id, value.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, value.GetProperty("icon").ValueKind);
        Assert.Equal(9u, value.GetProperty("version").GetUInt32());
    }
}

/// <summary>Ambos detalles y ambas filas toleran la respuesta anterior y exponen la nueva marca solo cuando existe.</summary>
public sealed class FormIconReadContractTests
{
    [Theory]
    [InlineData(typeof(FormDetailResponse))]
    [InlineData(typeof(FormSummaryResponse))]
    [InlineData(typeof(FormCatalogResponse))]
    [InlineData(typeof(FormCatalogRow))]
    public void Only_an_explicit_signal_advertises_editing_even_when_the_icon_is_already_stored(Type type)
    {
        foreach (var enabled in new bool?[] { null, false, true })
        {
            var json = enabled is null ? """{"name":"Visita","icon":"📝"}""" :
                JsonSerializer.Serialize(new { name = "Visita", icon = "📝", iconEditingEnabled = enabled });
            var model = JsonSerializer.Deserialize(json, type, JsonSerializerOptions.Web);
            var actual = JsonSerializer.SerializeToElement(model, type, JsonSerializerOptions.Web);
            Assert.Equal("📝", actual.GetProperty("icon").GetString());
            Assert.Equal(enabled == true, actual.TryGetProperty("iconEditingEnabled", out var signal) && signal.GetBoolean());
        }
    }

    [Theory]
    [InlineData(typeof(FormDetailResponse))]
    [InlineData(typeof(FormSummaryResponse))]
    [InlineData(typeof(FormCatalogResponse))]
    [InlineData(typeof(FormCatalogRow))]
    public void An_optional_icon_round_trips_without_replacing_the_name(Type type)
    {
        foreach (var icon in new string?[] { null, "👩🏽‍💻" })
        {
            var json = icon is null ? """{"name":"Visita"}""" : """{"name":"Visita","icon":"👩🏽‍💻"}""";
            var response = JsonSerializer.Deserialize(json, type, JsonSerializerOptions.Web);
            var result = JsonSerializer.SerializeToElement(response, type, JsonSerializerOptions.Web);
            Assert.Equal("Visita", result.GetProperty("name").GetString());
            Assert.Equal(icon is not null, result.TryGetProperty("icon", out var shown));
            if (icon is not null) Assert.Equal(icon, shown.GetString());
        }
    }
}
