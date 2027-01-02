using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Features;

/// <summary>Entrega 2 de Módulos por HTTP, con dos copias y dos organizaciones: la prueba única, el precio que no se edita y el tope que rige.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ModulePriceTrialAndLimitTests(ApiFactory factory)
{
    private const string Key = "assistant";
    private const string Limit = "assistant.dailyMessages";
    private const string Modules = "/api/organization/modules";
    private const string Catalog = "/api/platform/modules";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_copies_start_one_trial_and_turning_it_off_does_not_give_another()
    {
        using var other = factory.WithWebHostBuilder(_ => { });
        using var op = await OperatorAsync();
        using var owner = Client(factory);
        var (_, tenant) = await OrganizationAsync(owner, "Prueba única");
        using var twin = Client(other);
        await CopySessionAsync(owner, twin);
        using var neighbor = Client(factory);
        await OrganizationAsync(neighbor, "Vecina sin prueba");

        await OfferAsync(op, allowsTrial: false);
        Assert.DoesNotContain("trial", Can(await ModuleAsync(owner)));
        await OfferAsync(op, allowsTrial: true);
        var before = await ModuleAsync(owner);
        Assert.Contains("trial", Can(before));
        var promise = before.GetProperty("trialOffer");
        var body = new
        {
            days = promise.GetProperty("days").GetInt32(),
            timeZoneId = promise.GetProperty("timeZoneId").GetString(),
            endsOn = promise.GetProperty("endsOn").GetString(),
        };

        // Lo que cambió desde que se revisó no gasta la prueba.
        using var stale = await PostAsync(owner, $"{Modules}/{Key}/trial", new { days = body.days + 1, body.timeZoneId, body.endsOn });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var empty = await PostAsync(owner, $"{Modules}/{Key}/trial", new { });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);

        var replies = await Task.WhenAll(PostAsync(owner, $"{Modules}/{Key}/trial", body), PostAsync(twin, $"{Modules}/{Key}/trial", body));
        using var started = Assert.Single(replies, reply => reply.StatusCode == HttpStatusCode.Created);
        using var late = Assert.Single(replies, reply => reply.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(ModuleTrialErrors.AlreadyUsedCode, await CodeAsync(late));
        var active = await ModuleAsync(twin);
        Assert.Equal("On", active.GetProperty("state").GetString());
        Assert.Equal(body.endsOn, active.GetProperty("endsOn").GetString());
        Assert.Equal("Trial", Assert.Single(active.GetProperty("sources").EnumerateArray()).GetProperty("source").GetString());
        Assert.DoesNotContain("trial", Can(active));
        Assert.Contains("trial", Can(await ModuleAsync(neighbor)));

        // La ficha la apaga solo con la versión que vio el operador, y la organización no puede volver a probar.
        var sheet = $"/api/platform/tenants/{tenant}/features";
        var row = (await op.GetFromJsonAsync<JsonElement>(sheet, Ct)).EnumerateArray().Single(item => item.GetProperty("key").GetString() == Key);
        var version = row.GetProperty("selfTrialVersion").GetUInt32();
        object Off(uint? seen) => new { enabled = false, source = "Manual", version = 0, reason = "Terminar la prueba", selfTrialVersion = seen };
        using var blind = await op.PutAsJsonAsync($"{sheet}/{Key}", Off(null), Ct);
        Assert.Equal(HttpStatusCode.Conflict, blind.StatusCode);
        using var off = await op.PutAsJsonAsync($"{sheet}/{Key}", Off(version), Ct);
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        var ended = await ModuleAsync(owner);
        Assert.NotEqual("On", ended.GetProperty("state").GetString());
        Assert.Equal("Platform", ended.GetProperty("endedBy").GetString());
        Assert.DoesNotContain("trial", Can(ended));
        using var again = await PostAsync(owner, $"{Modules}/{Key}/trial", body);
        Assert.Equal(ModuleTrialErrors.AlreadyUsedCode, await CodeAsync(again));
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ModuleTrials.CountAsync(item => item.TenantId == tenant, Ct));
    }

    [Fact]
    public async Task A_published_price_respects_the_notice_and_is_never_replaced()
    {
        using var op = await OperatorAsync();
        await OfferAsync(op, allowsTrial: false);
        var detail = await op.GetFromJsonAsync<JsonElement>($"{Catalog}/{Key}", Ct);
        var earliest = DateOnly.Parse(detail.GetProperty("earliestStartsOn").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        // Las corridas comparten la base: se busca un día que nadie haya usado.
        var day = earliest.AddDays(Random.Shared.Next(1, 20_000));
        object Price(DateOnly startsOn, decimal amount, int messages = 10, string currency = "ARS") => new
        {
            amount = new { amount, currency },
            startsOn,
            limits = new[] { new { key = Limit, value = new { count = messages } } },
            reason = "Precio de ensayo",
        };
        using var early = await PostAsync(op, $"{Catalog}/{Key}/prices", Price(earliest.AddDays(-1), 100));
        Assert.Equal(ModulePriceErrors.InvalidCode, await CodeAsync(early));
        using var foreign = await PostAsync(op, $"{Catalog}/{Key}/prices", Price(day, 100, currency: "USD"));
        Assert.Equal(ModulePriceErrors.InvalidCode, await CodeAsync(foreign));
        using var above = await PostAsync(op, $"{Catalog}/{Key}/prices", Price(day, 100, messages: 1_000_000_000));
        Assert.Equal(ModulePriceErrors.InvalidCode, await CodeAsync(above));

        var race = await Task.WhenAll(PostAsync(op, $"{Catalog}/{Key}/prices", Price(day, 1500.5m)), PostAsync(op, $"{Catalog}/{Key}/prices", Price(day, 1600)));
        Assert.Single(race, reply => reply.StatusCode == HttpStatusCode.Created);
        Assert.Equal(ModulePriceErrors.DuplicateCode, await CodeAsync(Assert.Single(race, reply => reply.StatusCode == HttpStatusCode.Conflict)));
        foreach (var reply in race) reply.Dispose();

        detail = await op.GetFromJsonAsync<JsonElement>($"{Catalog}/{Key}?pageSize=100", Ct);
        var saved = detail.GetProperty("prices").GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("price").GetProperty("startsOn").GetString() == day.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("Precio de ensayo", saved.GetProperty("reason").GetString());
        Assert.Equal(10, Assert.Single(saved.GetProperty("price").GetProperty("limits").EnumerateArray()).GetProperty("value").GetProperty("count").GetInt32());

        using var owner = Client(factory);
        await OrganizationAsync(owner, "Ve el precio que viene");
        var next = (await ModuleAsync(owner)).GetProperty("nextPrice");
        Assert.Equal("America/Argentina/Buenos_Aires", next.GetProperty("timeZoneId").GetString());
        Assert.DoesNotContain("Precio de ensayo", next.GetRawText());
        using var denied = await owner.GetAsync($"{Catalog}/{Key}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task An_exception_rules_only_in_its_organization_until_it_is_removed()
    {
        using var op = await OperatorAsync();
        using var owner = Client(factory);
        var (_, tenant) = await OrganizationAsync(owner, "Con excepción");
        using var neighbor = Client(factory);
        var (_, near) = await OrganizationAsync(neighbor, "Sin excepción");
        var path = $"/api/platform/tenants/{tenant}/limits";
        var initial = await LimitAsync(op, tenant);
        Assert.Equal(0u, initial.GetProperty("version").GetUInt32());
        var maximum = initial.GetProperty("platformMax").GetProperty("count").GetInt32();
        object Exception(int count, uint version) => new { value = new { count }, version, reason = "Acuerdo de ensayo" };

        using var above = await op.PutAsJsonAsync($"{path}/{Limit}", Exception(maximum + 1, 0), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, above.StatusCode);
        using var unknown = await op.PutAsJsonAsync($"{path}/assistant.nope", Exception(1, 0), Ct);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        var race = await Task.WhenAll(op.PutAsJsonAsync($"{path}/{Limit}", Exception(maximum - 1, 0), Ct), op.PutAsJsonAsync($"{path}/{Limit}", Exception(maximum - 2, 0), Ct));
        Assert.Single(race, reply => reply.StatusCode == HttpStatusCode.OK);
        Assert.Single(race, reply => reply.StatusCode == HttpStatusCode.Conflict);
        foreach (var reply in race) reply.Dispose();

        var changed = await LimitAsync(op, tenant);
        Assert.Equal("Override", changed.GetProperty("source").GetString());
        var ruling = changed.GetProperty("effective").GetProperty("count").GetInt32();
        Assert.InRange(ruling, maximum - 2, maximum - 1);
        Assert.Equal(ruling, await ResolveAsync(tenant));
        Assert.Equal(maximum, await ResolveAsync(near));
        Assert.Equal("Platform", (await LimitAsync(op, near)).GetProperty("source").GetString());

        using var old = await RemoveAsync(op, $"{path}/{Limit}", 0);
        Assert.Equal(HttpStatusCode.Conflict, old.StatusCode);
        using var removed = await RemoveAsync(op, $"{path}/{Limit}", changed.GetProperty("version").GetUInt32());
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(maximum, await ResolveAsync(tenant));
    }

    private async Task<int?> ResolveAsync(Guid tenant)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var lease = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        return (await scope.ServiceProvider.GetRequiredService<ModuleLimitResolver>().ResolveAsync(Limit, tenant, Ct)).Count;
    }

    private async Task<HttpClient> OperatorAsync()
    {
        var client = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId,
            [PlatformPermissions.Modules.Manage, PlatformPermissions.Tenants.Manage], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return client;
    }

    private async Task<(Guid User, Guid Tenant)> OrganizationAsync(HttpClient client, string name)
    {
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, account, name, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenant);
        return (account.UserId, tenant);
    }

    private static Task CopySessionAsync(HttpClient from, HttpClient to)
    {
        to.DefaultRequestHeaders.Authorization = from.DefaultRequestHeaders.Authorization;
        return Task.CompletedTask;
    }

    private static async Task OfferAsync(HttpClient op, bool allowsTrial)
    {
        var row = (await op.GetFromJsonAsync<JsonElement>(Catalog, Ct)).EnumerateArray().Single(item => item.GetProperty("key").GetString() == Key);
        using var saved = await op.PutAsJsonAsync($"{Catalog}/{Key}",
            new { offered = true, version = row.GetProperty("version").GetUInt32(), reason = "Oferta de ensayo", allowsTrial }, Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
    }

    private static async Task<JsonElement> ModuleAsync(HttpClient client) =>
        Assert.Single((await client.GetFromJsonAsync<JsonElement>($"{Modules}?key={Key}", Ct)).EnumerateArray());

    private static async Task<JsonElement> LimitAsync(HttpClient op, Guid tenant) =>
        (await op.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{tenant}/limits", Ct)).EnumerateArray()
            .Single(item => item.GetProperty("key").GetString() == Limit);

    private static string?[] Can(JsonElement module) => [.. module.GetProperty("can").EnumerateArray().Select(item => item.GetString())];

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    private static async Task<HttpResponseMessage> RemoveAsync(HttpClient client, string path, uint version)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, path) { Content = JsonContent.Create(new { version, reason = "Fin del acuerdo" }) };
        return await client.SendAsync(request, Ct);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();
}
