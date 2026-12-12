using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.Json;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Json;

/// <summary>
/// textos-libres.md, nivel 1: las partes que lleva adentro un pedido (<c>*HttpInput</c>, como una opción o los filtros de un
/// catálogo) limpian sus textos igual que el pedido: sin espacios a los lados, sin invisibles peligrosos y vacío como null.
/// </summary>
public sealed class NestedInputJsonTests
{
    [Theory]
    [InlineData("{}", null)]
    [InlineData("{\"offerWhen\":null}", null)]
    [InlineData("{\"offerWhen\":\"\"}", "")]
    [InlineData("{\"offerWhen\":\"  Cafe\\u0301\\u200B  \"}", "Café")]
    public void An_explicit_empty_offer_description_is_distinct_from_omission_and_null(string json, string? value)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonConfiguration.ConfigureJson(options);

        var request = JsonSerializer.Deserialize<UpdateFormDraftHttpRequest>(json, options);
        Assert.NotNull(request);
        Assert.Equal(value, request.OfferWhen);
    }

    [Fact]
    public void The_parts_of_a_request_clean_their_texts_like_the_request()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonConfiguration.ConfigureJson(options);
        const string json = """
            {"name":" Colores ","items":[{"localId":"n1","code":" ROJ\u200B ","text":"  Rojo­  ","detail":"   "}],"filters":{"detail":" role "}}
            """;

        var request = JsonSerializer.Deserialize<CreateFormCatalogHttpRequest>(json, options)!;

        Assert.Equal("Colores", request.Name);
        var item = Assert.Single(request.Items!);
        Assert.Equal(("ROJ", "Rojo", (string?)null), (item.Code, item.Text, item.Detail));
        Assert.Equal("role", request.Filters!.Detail);
    }

    /// <summary>
    /// Los valores de los campos de una opción (E13) limpian cada texto: un CUIT pegado con un zero-width space se compara igual que
    /// el escrito, solo un invisible queda como texto vacío («Obligatorio» no lo acepta) y un <c>\u0000</c>, que PostgreSQL no guarda
    /// en un jsonb, se descarta. Un sí/no y un <c>null</c>, que limpia, quedan como vinieron.
    /// </summary>
    [Fact]
    public void The_values_of_an_option_fields_clean_each_text_and_keep_the_rest()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonConfiguration.ConfigureJson(options);
        Guid cuit = Guid.NewGuid(), blank = Guid.NewGuid(), control = Guid.NewGuid(), name = Guid.NewGuid(), yes = Guid.NewGuid(),
            cleared = Guid.NewGuid();
        var json = $$$"""
            {"name":"Proveedores","items":[{"localId":"n1","code":"P1","text":"Uno","fields":{
              "{{{cuit}}}":" 20-12345678-9\u200B ","{{{blank}}}":"\u200B","{{{control}}}":"a\u0000b",
              "{{{name}}}":"Cafe\u0301","{{{yes}}}":true,"{{{cleared}}}":null}}]}
            """;

        var request = JsonSerializer.Deserialize<CreateFormCatalogHttpRequest>(json, options)!;

        var fields = Assert.Single(request.Items!).Fields!;
        Assert.Equal("20-12345678-9", fields[cuit]!.Value.GetString());
        Assert.Equal("", fields[blank]!.Value.GetString());
        Assert.Equal("ab", fields[control]!.Value.GetString());
        Assert.Equal("Café".Normalize(), fields[name]!.Value.GetString());
        Assert.Equal(JsonValueKind.True, fields[yes]!.Value.ValueKind);
        Assert.Null(fields[cleared]);
    }

    [Fact]
    public void A_list_of_texts_cleans_each_one_and_keeps_an_emptied_one_as_empty()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonConfiguration.ConfigureJson(options);
        // «Café» escrito en NFD y con un zero-width space pegado, como sale de copiar y pegar.
        const string json = """
            {"name":"Clientes","filters":{"conditions":[{"column":"tags","operator":"hasAny","values":[" Cafe\u0301\u200B ","   ",null]}]}}
            """;

        var request = JsonSerializer.Deserialize<CreateFormCatalogHttpRequest>(json, options)!;

        var condition = Assert.Single(request.Filters!.Conditions!);
        Assert.Equal<string?>(["Café", "", null], condition.Values!);
        Assert.Equal("Café".Normalize(), condition.Values![0]);
    }
}
