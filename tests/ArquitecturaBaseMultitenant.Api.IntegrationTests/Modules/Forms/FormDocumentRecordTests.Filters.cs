using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Compatibilidad y aislamiento de los filtros privados de Documentos recibidos en búsqueda y facetas.</summary>
public sealed partial class FormDocumentRecordTests
{
    [Fact]
    public async Task Document_filters_reject_invalid_or_ambiguous_selections_on_both_routes()
    {
        var (browser, _, _) = await FormsTestData.BusinessAsync(Factory, "Validar filtros");
        using var client = browser;
        var id = Guid.NewGuid();
        object[] invalid =
        [
            new { form = id, forms = new[] { id } },
            new { form = id, forms = Array.Empty<Guid>() },
            new { forms = new[] { id, Guid.Empty } },
            new { forms = Enumerable.Repeat(id, FormLimits.MaxRecordFilterValues + 1).ToArray() },
        ];
        foreach (var route in new[] { "search", "facets" })
        {
            foreach (var body in invalid)
            {
                using var result = await client.PostAsJsonAsync($"{DocumentCollection}/{route}", body, Ct);
                Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
            }
        }
    }

    [Fact]
    public async Task Document_filters_offer_another_company_or_form_without_dropping_the_other_dimension()
    {
        var (browser, tenant, owner) = await FormsTestData.BusinessAsync(Factory, "Opciones combinadas");
        using var client = browser;
        var north = await OrganizationJourney.CreateCompanyAsync(client, "Norte", Ct);
        var south = await OrganizationJourney.CreateCompanyAsync(client, "Sur", Ct);
        var first = await SeedFormAsync(tenant, owner);
        var second = await SeedFormAsync(tenant, owner, prefix: "SEG");
        var third = await SeedFormAsync(tenant, owner, prefix: "TER");
        await SeedDocumentAsync(tenant, owner, first, 'a', "Norte", null, companyId: north);
        await SeedDocumentAsync(tenant, owner, first, 'b', "Sur", null, companyId: south);
        await SeedDocumentAsync(tenant, owner, second, 'c', "Norte", null, companyId: north);
        await SeedDocumentAsync(tenant, owner, third, 'd', "Sin empresa", null);
        var selected = new { form = first.DefinitionId, companies = new[] { north } };
        using var result = await client.PostAsJsonAsync($"{DocumentCollection}/facets", selected, Ct);
        result.EnsureSuccessStatusCode();
        using var json = await result.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        var facets = json!.RootElement;
        Assert.Equal(1, facets.GetProperty("total").GetInt32());
        Assert.Equal(1, Assert.Single(facets.GetProperty("states").EnumerateArray()).GetProperty("count").GetInt32());
        Assert.Equal(new[] { north, south }.Order(), facets.GetProperty("companies").EnumerateArray()
            .Select(row => row.GetProperty("id").GetGuid()).Order());
        Assert.Equal(new[] { first.DefinitionId, second.DefinitionId }.Order(), facets.GetProperty("forms").EnumerateArray()
            .Select(row => row.GetProperty("id").GetGuid()).Order());
    }

    [Fact]
    public async Task Document_filters_keep_the_legacy_form_and_scope_the_selection_before_paging_and_counting()
    {
        var (browser, tenant, owner) = await FormsTestData.BusinessAsync(Factory, "Documentos internos");
        using var client = browser;
        var (other, foreignTenant, foreignOwner) = await FormsTestData.BusinessAsync(Factory, "Documentos externos");
        using var foreign = other;
        var external = await SeedFormAsync(foreignTenant, foreignOwner);
        await SeedDocumentAsync(foreignTenant, foreignOwner, external, 'd', "Externo", null);
        var first = await SeedFormAsync(tenant, owner);
        var second = await SeedFormAsync(tenant, owner, prefix: "SEG");
        var third = await SeedFormAsync(tenant, owner, prefix: "TER");
        var a = await SeedDocumentAsync(tenant, owner, first, 'a', "Primero", null);
        var b = await SeedDocumentAsync(tenant, owner, second, 'b', "Segundo", null);
        var c = await SeedDocumentAsync(tenant, owner, third, 'c', "Tercero", null);

        Guid[] ownForms = [first.DefinitionId, second.DefinitionId, third.DefinitionId];
        await AssertSelectionAsync(new { form = first.DefinitionId }, [a.Id], ownForms);
        await AssertSelectionAsync(new { forms = Array.Empty<Guid>() }, [a.Id, b.Id, c.Id], ownForms);
        await AssertSelectionAsync(new { forms = new[] { external.DefinitionId } }, [], ownForms);
        await AssertSelectionAsync(new { forms = Enumerable.Repeat(first.DefinitionId, FormLimits.MaxRecordFilterValues) },
            [a.Id], ownForms);
        Guid[] selected = [first.DefinitionId, second.DefinitionId, first.DefinitionId, external.DefinitionId];
        await AssertSelectionAsync(new { forms = selected, companies = new[] { "none" } },
            [a.Id, b.Id], ownForms);
        await AssertSelectionAsync(new { forms = selected, states = new[] { "Discarded" } }, [], []);
        foreach (var digit in "012345678")
            await SeedDocumentAsync(tenant, owner, first, digit, $"Otra visita {digit}", null);
        using var partial = await client.PostAsJsonAsync($"{DocumentCollection}/search",
            new { forms = selected, page = 2, pageSize = 10 }, Ct);
        partial.EnsureSuccessStatusCode();
        using var page = await partial.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(11, page!.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Single(page.RootElement.GetProperty("items").EnumerateArray());
        using var totals = await client.PostAsJsonAsync($"{DocumentCollection}/facets", new { forms = selected }, Ct);
        totals.EnsureSuccessStatusCode();
        using var summary = await totals.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(11, summary!.RootElement.GetProperty("total").GetInt32());

        async Task AssertSelectionAsync(object filters, Guid[] expected, Guid[] formIds)
        {
            using var rows = await client.PostAsJsonAsync($"{DocumentCollection}/search", filters, Ct);
            rows.EnsureSuccessStatusCode();
            using var data = await rows.Content.ReadFromJsonAsync<JsonDocument>(Ct);
            Assert.Equal(expected.Length, data!.RootElement.GetProperty("totalCount").GetInt32());
            Assert.Equal(expected.Order(), data.RootElement.GetProperty("items").EnumerateArray()
                .Select(row => row.GetProperty("id").GetGuid()).Order());
            using var counts = await client.PostAsJsonAsync($"{DocumentCollection}/facets", filters, Ct);
            counts.EnsureSuccessStatusCode();
            using var facets = await counts.Content.ReadFromJsonAsync<JsonDocument>(Ct);
            Assert.Equal(expected.Length, facets!.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(formIds.Order(), facets.RootElement.GetProperty("forms").EnumerateArray()
                .Select(row => row.GetProperty("id").GetGuid()).Order());
        }
    }
}
