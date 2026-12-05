using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E15 · B6 (precisión 7 y decisión 143): los conteos de «Filtros» por HTTP sobre el mismo formulario de la B4. Cada dimensión cuenta
/// las respuestas que cumplen todos los filtros menos el suyo; las opciones históricas quedan en cero; «elegir varias» cuenta una
/// respuesta en cada opción; una dimensión trae hasta 20 opciones con <c>hasMore</c> y <c>facet-options</c> pagina y busca el resto.
/// </summary>
public sealed partial class FormRecordsTests
{
    [Fact]
    public async Task Each_dimension_counts_the_records_that_meet_every_filter_but_its_own()
    {
        var world = await SeedAsync("Conteos");
        var company = world.Company.ToString("D");
        var (member, contact) = ($"Member:{world.OwnerId:D}", $"Contact:{world.Contact:D}");

        // Solo la empresa (R2): «Empresa» la ignora (cuatro sin empresa y una con ella) y «Versión» no.
        var byCompany = await FacetsAsync(world, new { companies = new[] { company } }, "company", "version");
        Assert.Equal(1, byCompany.GetProperty("total").GetInt32());
        Assert.Equal(["none=4", $"{company}=1"], Options(byCompany, "company"));
        Assert.Equal(["3=0", "1=1"], Options(byCompany, "version"));

        // Solo la versión 1 (R1 y R2): «Versión» la ignora y «Estado» cuenta Abierto y la retirada Cerrado.
        var byVersion = await FacetsAsync(world, new { versions = new[] { 1 } }, "version", Field(world.State));
        Assert.Equal(2, byVersion.GetProperty("total").GetInt32());
        Assert.Equal(["3=3", "1=2"], Options(byVersion, "version"));
        Assert.Equal([$"{world.Open:D}=1", $"{world.Closed:D}=1*"], Options(byVersion, Field(world.State)));

        // Solo el contacto (R5): «Cargó» lo ignora y «Empresa» no.
        var byRespondent = await FacetsAsync(world, new { respondents = new[] { new { kind = "Contact", id = world.Contact } } },
            "respondent", "company");
        Assert.Equal(1, byRespondent.GetProperty("total").GetInt32());
        Assert.Equal([$"{member}=4", $"{contact}=1"], Options(byRespondent, "respondent"));
        Assert.Equal(["none=1", $"{company}=0"], Options(byRespondent, "company"));

        // Solo «Cerrado» (R1): «Estado» ignora su condición y «Fallas», que la v1 no preguntaba, no.
        var byState = await FacetsAsync(world, new
        {
            conditions = new[] { new { fieldId = world.State, @operator = "in", values = new[] { world.Closed.ToString() } } },
        }, Field(world.State), Field(world.Faults));
        Assert.Equal(1, byState.GetProperty("total").GetInt32());
        Assert.Equal([$"{world.Open:D}=2", $"{world.Closed:D}=1*"], Options(byState, Field(world.State)));
        Assert.Equal((3, 2, 0), Answers(byState, Field(world.State)));
        Assert.Equal([$"{world.Questions[3][6].Options[0].ChoiceId:D}=0", $"{world.Noise:D}=0"], Options(byState, Field(world.Faults)));
        Assert.Equal((0, 1, 1), Answers(byState, Field(world.Faults)));

        // «Recibida» ignora su rango: con uno que no trae nada cuenta lo mismo que sin filtros.
        var all = await FacetsAsync(world, null, "received");
        var none = await FacetsAsync(world, new { received = new { fromUtc = StartUtc.AddYears(-5), toUtc = StartUtc.AddYears(-4) } },
            "received");
        Assert.Equal((5, 0), (all.GetProperty("total").GetInt32(), none.GetProperty("total").GetInt32()));
        Assert.Equal(Options(all, "received"), Options(none, "received"));
        Assert.Equal(["Today", "Last7Days", "ThisMonth"], Options(all, "received").Select(option => option.Split('=')[0]));
    }

    [Fact]
    public async Task A_multi_choice_record_counts_in_each_option_and_the_historic_options_stay_in_zero()
    {
        var world = await SeedAsync("Historicas");

        var total = await FacetsAsync(world, null);
        Assert.Equal(5, total.GetProperty("total").GetInt32());
        Assert.Empty(total.GetProperty("dimensions").EnumerateArray());

        // La versión 3 (R3, R4 y R5): R4 eligió Frío y Ruido y cuenta en las dos.
        var facets = await FacetsAsync(world, new { versions = new[] { 3 } }, Field(world.Faults), Field(world.Urgent),
            Field(world.Liters), Field(world.State), Field(world.Customer));
        Assert.Equal(3, facets.GetProperty("total").GetInt32());
        Assert.Equal([$"{world.Questions[3][6].Options[0].ChoiceId:D}=1", $"{world.Noise:D}=1"], Options(facets, Field(world.Faults)));
        Assert.Equal((1, 2, 0), Answers(facets, Field(world.Faults)));
        Assert.Equal(["true=1", "false=1"], Options(facets, Field(world.Urgent)));
        // Un número no tiene opciones: solo sus conteos, con el cero como respuesta.
        Assert.Empty(Options(facets, Field(world.Liters)));
        Assert.False(Dimension(facets, Field(world.Liters)).GetProperty("hasMore").GetBoolean());
        Assert.Equal((2, 1, 0), Answers(facets, Field(world.Liters)));
        // Cerrado ya no está en la versión activa y nadie de la v3 la eligió: queda, en cero y retirada.
        Assert.Equal([$"{world.Open:D}=1", $"{world.Closed:D}=0*"], Options(facets, Field(world.State)));
        // Las del catálogo, con la etiqueta sellada: las de la v1 quedan en cero, y retiradas porque el catálogo ya no existe.
        Assert.Equal(["Molino Oeste=1*", "Granja Este=1*", "Lácteos Sur=0*", "Frigorífico Norte=0*"],
            Options(facets, Field(world.Customer), byLabel: true));
    }

    [Fact]
    public async Task Twenty_options_bring_has_more_and_facet_options_pages_and_searches_the_rest()
    {
        var world = await SeedAsync("Opciones");
        Guid[] companies = [.. Enumerable.Range(0, 25).Select(_ => Guid.NewGuid())];
        await AddCompanyRecordsAsync(world, companies);

        // «Sin empresa» y las 26 empresas, cada una en una respuesta: primero la sin empresa y después las más recientes.
        var facets = await FacetsAsync(world, null, "company");
        var preview = Options(facets, "company");
        Assert.Equal(20, preview.Length);
        Assert.True(Dimension(facets, "company").GetProperty("hasMore").GetBoolean());
        Assert.Equal(["none=4", $"{companies[^1]:D}=1"], preview[..2]);

        var (status, second) = await PostAsync(world, "facet-options", new { dimension = "company", page = 2, pageSize = 20 });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(27, second.GetProperty("totalCount").GetInt32());
        Assert.Equal([.. companies[..6].AsEnumerable().Reverse().Select(id => id.ToString("D")), world.Company.ToString("D")],
            second.GetProperty("items").EnumerateArray().Select(option => option.GetProperty("value").GetString()));

        // Buscar sin acentos ni mayúsculas: en las opciones propias, en la etiqueta sellada del catálogo y en los nombres.
        Assert.Equal(["Cerrado=0*"], await SearchOptionsAsync(world, Field(world.State), "CERR", new { versions = new[] { 3 } }));
        Assert.Equal(["Lácteos Sur=1*"], await SearchOptionsAsync(world, Field(world.Customer), "lacteos"));
        Assert.Equal(["Frigorífico Norte=1*"], await SearchOptionsAsync(world, Field(world.Customer), "FRIGORÍFICO"));
        // En el catálogo la base busca y pagina: «ÉS» trae Oeste y Este (no Lácteos), con su total y la más reciente primero.
        var (found, labels) = await PostAsync(world, "facet-options",
            new { dimension = Field(world.Customer), search = "ÉS", pageSize = 20 });
        Assert.Equal(HttpStatusCode.OK, found);
        Assert.Equal(2, labels.GetProperty("totalCount").GetInt32());
        Assert.Equal(["Molino Oeste=1*", "Granja Este=1*"],
            labels.GetProperty("items").EnumerateArray().Select(option => Option(option, byLabel: true)));
        Assert.Empty(await SearchOptionsAsync(world, Field(world.Customer), "%"));
        Assert.Empty(await SearchOptionsAsync(world, "respondent", "nadie-con-este-nombre"));
        Assert.Empty(await SearchOptionsAsync(world, "company", "ninguna-con-este-nombre"));
    }

    [Fact]
    public async Task An_unknown_or_foreign_dimension_is_400_a_foreign_form_is_404_and_without_records_read_is_403()
    {
        var world = await SeedAsync("Errores de conteos");

        var (unknown, unknownBody) = await PostAsync(world, "facets", new { dimensions = new[] { "empresa" } });
        Assert.Equal(HttpStatusCode.BadRequest, unknown);
        Assert.Equal(FormRecordFilterErrors.InvalidCode, unknownBody.GetProperty("code").GetString());
        var (foreign, foreignBody) = await PostAsync(world, "facet-options", new { dimension = Field(Guid.NewGuid()) });
        Assert.Equal(HttpStatusCode.BadRequest, foreign);
        Assert.Equal(FormRecordFilterErrors.InvalidCode, foreignBody.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(world, "facet-options", new { })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(world, "facet-options", new { dimension = "company", pageSize = 7 })).Status);

        var missing = world with { FormId = Guid.NewGuid() };
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(missing, "facets", new { dimensions = new[] { "company" } })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(missing, "facet-options", new { dimension = "company" })).Status);
        var (other, _, _) = await FormsTestData.BusinessAsync(factory, "Ajena de conteos");
        var (foreignForm, foreignFormBody) = await PostAsync(world with { Client = other }, "facets", new { dimensions = new[] { "company" } });
        Assert.Equal(HttpStatusCode.NotFound, foreignForm);
        Assert.Equal(FormDefinitionErrors.NotFoundCode, foreignFormBody.GetProperty("code").GetString());

        var reader = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.Read);
        var forbidden = world with { Client = reader };
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(forbidden, "facets", new { })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(forbidden, "facet-options", new { dimension = "company" })).Status);
    }

    private static string Field(Guid fieldId) => $"field:{fieldId:D}";

    private static async Task<JsonElement> FacetsAsync(World world, object? filters, params string[] dimensions)
    {
        var (status, body) = await PostAsync(world, "facets", new { filters, dimensions });
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return body;
    }

    private static async Task<string[]> SearchOptionsAsync(World world, string dimension, string search, object? filters = null)
    {
        var (status, page) = await PostAsync(world, "facet-options", new { filters, dimension, search, pageSize = 20 });
        Assert.True(status == HttpStatusCode.OK, page.ToString());
        return [.. page.GetProperty("items").EnumerateArray().Select(option => Option(option, byLabel: true))];
    }

    private static JsonElement Dimension(JsonElement facets, string key) =>
        facets.GetProperty("dimensions").EnumerateArray().Single(dimension => dimension.GetProperty("key").GetString() == key);

    // Las opciones de una dimensión en su orden, como «valor=cantidad», con «*» si está retirada.
    private static string[] Options(JsonElement facets, string key, bool byLabel = false) =>
        [.. Dimension(facets, key).GetProperty("options").EnumerateArray().Select(option => Option(option, byLabel))];

    private static string Option(JsonElement option, bool byLabel) =>
        $"{option.GetProperty(byLabel ? "label" : "value").GetString()}={option.GetProperty("count").GetInt32()}"
        + (option.GetProperty("retired").GetBoolean() ? "*" : string.Empty);

    private static (int Answered, int Unanswered, int NotAsked) Answers(JsonElement facets, string key)
    {
        var dimension = Dimension(facets, key);
        return (dimension.GetProperty("answered").GetInt32(), dimension.GetProperty("unanswered").GetInt32(),
            dimension.GetProperty("notAsked").GetInt32());
    }

    // Una respuesta de la versión 3 por cada empresa, de la más vieja a la más nueva, después de las cinco del formulario.
    private async Task AddCompanyRecordsAsync(World world, Guid[] companies)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(world.TenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            for (var index = 0; index < companies.Length; index++)
            {
                var submittedAtUtc = StartUtc.AddHours(5 + index);
                db.Add(FormRecord.CreateMember(world.FormId, world.VersionIds[3], 6 + index, $"whatsapp:{Guid.CreateVersion7():D}",
                    "whatsapp", world.OwnerId, [companies[index]], submittedAtUtc, submittedAtUtc));
            }

            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }
}
