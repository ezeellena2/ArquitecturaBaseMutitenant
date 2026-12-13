using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Consultas constantes de las rutas de los datos de las personas (KAN-722).</summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormPersonDataQueryCountTests(ApiFactory factory)
{
    private const int Volume = FormQueryCountStage.Volume;
    private const string PersonData = FormsTestData.Forms + "/person-data";

    [Fact]
    [ConstantQueryRoute("GET /api/organization/forms/person-data")]
    [ConstantQueryRoute("GET /api/organization/forms/person-data/catalogs")]
    [ConstantQueryRoute("GET /api/organization/forms/person-data/options")]
    [ConstantQueryRoute("GET /api/organization/forms/person-data/values")]
    [ConstantQueryRoute("GET /api/organization/forms/person-data/{id}/options")]
    public async Task Person_data_routes_make_the_same_queries_for_few_or_many_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var stage = await FormQueryCountStage.OpenAsync(factory, "Consultas de datos");
        var members = await stage.MembersAsync(Volume, "Persona", ct);
        var (dataIds, forms) = await SeedAsync(stage, members, ct);
        for (var index = 0; index < forms.Length; index++)
            await FormsTestData.UseInDraftAsync(factory, stage.TenantId, forms[index], dataIds[index]);

        await stage.AssertGetAsync("GET /api/organization/forms/person-data", PersonData, ct);
        await stage.AssertGetAsync("GET /api/organization/forms/person-data/catalogs", $"{PersonData}/catalogs", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/person-data/values", $"{PersonData}/values", ct);
        await stage.AssertGetAsync("GET /api/organization/forms/person-data/{id}/options",
            $"{PersonData}/{dataIds[0]:D}/options", ct);

        // Solo lista los datos activos con catálogo, y una organización tiene 20 como mucho: la página grande trae esos 20.
        await ConstantQueryCount.AssertAsync(stage.Recorder, "GET /api/organization/forms/person-data/options",
            () => ConstantQueryCount.GetPageAsync(stage.Client, $"{PersonData}/options", ConstantQueryCount.Rows, ct),
            () => AssertActiveOptionsAsync(stage.Client, ct));
    }

    private static async Task AssertActiveOptionsAsync(HttpClient client, CancellationToken ct)
    {
        using var response = await client.GetAsync($"{PersonData}/options?pageSize=100", ct);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        using var result = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        Assert.Equal(FormPersonDataDefinition.MaxActive, result.RootElement.GetProperty("items").GetArrayLength());
    }

    // Un catálogo y un dato por fila (los primeros 20 activos, los demás dados de baja) y, en cada persona, un valor por dato activo.
    private static async Task<(Guid[] DataIds, Guid[] FormIds)> SeedAsync(FormQueryCountStage stage,
        (Guid MemberId, Guid UserId)[] members, CancellationToken ct)
    {
        var dataIds = new Guid[Volume];
        var formIds = new Guid[FormPersonDataDefinition.MaxActive];
        await stage.SaveAsync((db, _, _) =>
        {
            var definitions = new List<FormPersonDataDefinition>(Volume);
            var choices = new Guid[FormPersonDataDefinition.MaxActive];
            for (var index = 0; index < Volume; index++)
            {
                var (catalog, items) = FormQueryCountStage.AddCatalog(db, $"Catálogo {index:D3}", index == 0 ? Volume : 2);
                var data = FormPersonDataDefinition.Create($"Dato {index:D3}", null, FormPersonDataType.Catalog, catalog.Id,
                    definitions).Value;
                data.Deactivate();
                definitions.Add(data);
                db.Add(data);
                dataIds[index] = data.Id;
                if (index < choices.Length) choices[index] = items[0].Id;
            }

            for (var index = 0; index < formIds.Length; index++)
            {
                Assert.True(definitions[index].Reactivate(definitions).IsSuccess);
                formIds[index] = FormQueryCountStage.Publish(db, $"Filtra {index:D3}", $"P{index:D3}", stage.OwnerId,
                    FormQueryCountStage.TextQuestion()).Id;
            }

            foreach (var member in members)
            {
                var values = FormPersonDataValues.Create(member.MemberId);
                values.Apply(Enumerable.Range(0, choices.Length)
                    .ToDictionary(index => dataIds[index], index => (string?)choices[index].ToString("D")));
                db.Add(values);
            }

            return Task.CompletedTask;
        }, ct);
        return (dataIds, formIds);
    }
}
