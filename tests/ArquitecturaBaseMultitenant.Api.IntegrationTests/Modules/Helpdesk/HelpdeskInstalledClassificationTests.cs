using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>
/// La aplicación como se instala. Lo único simulado es la red hacia Jira y OpenRouter: si una pieza deja de registrarse,
/// el pedido sale sin clasificar y esta prueba falla.
/// </summary>
public sealed partial class HelpdeskInstalledClassificationTests
{
    private const string Jira = "/api/platform/settings/integrations/jira";
    private const string OpenRouter = "/api/platform/settings/integrations/openrouter";
    private const string Budgets = "/api/platform/helpdesk/settings";
    private const string Limits = "/api/organization/helpdesk/limits";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Money Usd(decimal amount) => new(amount, CurrencyCode.Create("USD").Value);

    [Fact]
    public async Task The_installed_app_classifies_only_after_platform_connects_and_funds_it()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        using var net = new Network();
        await using var app = Install(database, net);
        using var admin = Client(app);
        await HelpdeskSettingsPersistenceTests.AuthorizeAsync(app, admin, PlatformPermissions.Settings.Manage);
        using var member = Client(app);
        var owner = await AccountJourney.RegisterAsync(app, member, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(app, member, owner, "Organización Reservada");

        // Jira conectado y sin IA: un solo pedido, sin clasificar y sin contactar a OpenRouter.
        await ConnectAsync(admin, Jira, new { version = 0, site = Network.Site, email = "servicio@example.test", apiKey = "jira-ficticia" });
        await SendAsync(app, member, tenant, "Sin conexión");
        Assert.False(net.LastTicket.TryGetProperty("priority", out _));
        Assert.Empty(net.Questions);

        // La clave sola tampoco enciende nada.
        await ConnectAsync(admin, OpenRouter, new { version = 0, apiKey = Network.Key });
        Assert.False(await OfferedAsync(member));
        await SendAsync(app, member, tenant, "Sin presupuesto");
        Assert.False(net.LastTicket.TryGetProperty("priority", out _));
        Assert.Empty(net.Questions);

        var settings = await FundAsync(admin, 0, 1m, 5m);
        Assert.True(await OfferedAsync(member));
        var id = await SendAsync(app, member, tenant, "No entro con lucia@example.test ni con 11 4444-5555");
        Assert.Equal("2", net.LastTicket.GetProperty("priority").GetProperty("id").GetString());
        Assert.Equal("31", net.LastTicket.GetProperty("components")[0].GetProperty("id").GetString());
        AssertMinimal(Assert.Single(net.Questions), tenant, id, owner.Email.Value);
        await AssertLedgerAsync(app.Services, id, held: true, 0m);

        // Mientras el costo no está disponible se conserva el máximo. Después lo reemplaza, una sola vez.
        Assert.Equal(new(0, false, true), await SettleAsync(app.Services));
        await AssertLedgerAsync(app.Services, id, held: true, 0m);
        net.Cost = 0.000213m;
        Assert.Equal(new(0, false, false), await SettleAsync(app.Services));
        Assert.Equal(new(0, false, false), await SettleAsync(app.Services));
        await AssertLedgerAsync(app.Services, id, held: false, 0.000213m);

        // Con el servicio caído el pedido sale igual, una vez.
        net.Down = true;
        await SendAsync(app, member, tenant, "Servicio caído");
        Assert.False(net.LastTicket.TryGetProperty("priority", out _));
        Assert.Equal(2, net.Questions.Count);

        // Un tope en cero la pausa antes de consultar.
        net.Down = false;
        await FundAsync(admin, settings, 0m, 5m);
        Assert.False(await OfferedAsync(member));
        await SendAsync(app, member, tenant, "En pausa");
        Assert.False(net.LastTicket.TryGetProperty("priority", out _));
        Assert.Equal(2, net.Questions.Count);
        Assert.Equal(5, net.Tickets);
    }

    [Fact]
    public async Task Simultaneous_deliveries_never_hold_more_than_the_budget_allows()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        using var net = new Network();
        await using var app = Install(database, net);
        using var admin = Client(app);
        await HelpdeskSettingsPersistenceTests.AuthorizeAsync(app, admin, PlatformPermissions.Settings.Manage);
        await ConnectAsync(admin, Jira, new { version = 0, site = Network.Site, email = "servicio@example.test", apiKey = "jira-ficticia" });
        await ConnectAsync(admin, OpenRouter, new { version = 0, apiKey = Network.Key });
        // Un centavo alcanza para el máximo de tres pedidos.
        await FundAsync(admin, 0, 0.01m, 5m);
        using var member = Client(app);
        var owner = await AccountJourney.RegisterAsync(app, member, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(app, member, owner, "Entregas simultáneas");
        var requests = new List<Guid>();
        foreach (var title in new[] { "Primero", "Segundo", "Tercero", "Cuarto" }) requests.Add(await CreateAsync(member, title));

        await Task.WhenAll(requests.Select(id => DeliverAsync(app.Services, tenant, id)));

        Assert.Equal(4, net.Tickets);
        Assert.Equal(3, net.Questions.Count);
        Assert.False(await OfferedAsync(member));
        await using var scope = app.Services.CreateAsyncScope();
        var periods = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<PlatformClassificationPeriod>()
            .AsNoTracking().ToListAsync(Ct);
        Assert.Equal(2, periods.Count);
        Assert.All(periods, period => Assert.InRange(period.Held, 0.008m, 0.01m));
    }

    private static WebApplicationFactory<Program> Install(ApiFactory database, Network net,
        Action<IServiceCollection>? customize = null) => database.WithWebHostBuilder(builder =>
    {
        HelpdeskTestHost.Configure(builder, syncWorker: false);
        builder.UseSetting("Authentication:Issuer", "https://localhost");
        builder.UseSetting("Helpdesk:Jira:BaseUrl", string.Empty);
        builder.UseSetting("Helpdesk:Jira:AccountEmail", string.Empty);
        builder.UseSetting("Helpdesk:Jira:ApiToken", string.Empty);
        builder.ConfigureTestServices(services =>
        {
            services.ConfigureAll<HttpClientFactoryOptions>(options =>
                options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = net.Handler()));
            customize?.Invoke(services);
        });
    });

    private static HttpClient Client(WebApplicationFactory<Program> app) =>
        app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task ConnectAsync(HttpClient admin, string path, object candidate, uint version = 0)
    {
        using var tested = await PlatformJourney.PostAsync(admin, path + "/test", candidate, Ct);
        var body = await tested.Content.ReadAsStringAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, tested.StatusCode);
        Assert.DoesNotContain(Network.Key, body, StringComparison.Ordinal);
        using var proof = JsonDocument.Parse(body);
        Assert.True(proof.RootElement.GetProperty("success").GetBoolean());
        var testId = proof.RootElement.GetProperty("testId").GetGuid();
        using var saved = await admin.PutAsJsonAsync(path, new { version, testId, reason = "Conexión de prueba" }, Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.DoesNotContain(Network.Key, await saved.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    private static async Task<uint> FundAsync(HttpClient admin, uint version, decimal daily, decimal monthly)
    {
        var json = HelpdeskSettingsPersistenceTests.BudgetJson;
        using var saved = await admin.PutAsJsonAsync(Budgets, new UpdateHelpdeskSettingsRequest(30, 5, 5, 90, 365, version,
            "Presupuesto de prueba", DailyClassificationBudget: Usd(daily), MonthlyClassificationBudget: Usd(monthly)), json, Ct);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        return (await saved.Content.ReadFromJsonAsync<HelpdeskSettingsResponse>(json, Ct))!.Version;
    }

    private static async Task<bool> OfferedAsync(HttpClient member) =>
        (await member.GetFromJsonAsync<JsonElement>(Limits, Ct)).TryGetProperty("classifies", out var value) && value.GetBoolean();

    private static async Task<Guid> SendAsync(WebApplicationFactory<Program> app, HttpClient member, Guid tenant, string title)
    {
        var id = await CreateAsync(member, title);
        await DeliverAsync(app.Services, tenant, id);
        return id;
    }

    private static async Task<Guid> CreateAsync(HttpClient member, string title)
    {
        using var created = await HelpdeskRequestPersistenceTests.SubmitAsync(member, Guid.NewGuid().ToString("N"), title);
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private static async Task DeliverAsync(IServiceProvider provider, Guid tenant, Guid id)
    {
        await StepAsync(provider, tenant, id);
        Assert.Equal(HelpdeskDeliveryState.Delivered, (await ReadAsync(provider, tenant, id)).DeliveryState);
    }

    private static async Task StepAsync(IServiceProvider provider, Guid tenant, Guid id)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        foreach (var step in services.GetServices<IHelpdeskSyncStep>())
            Assert.True((await step.ExecuteAsync(id, Ct)).IsSuccess);
    }

    private static async Task<HelpdeskClassificationSettlementResult> SettleAsync(IServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IHelpdeskClassificationSettlement>().RunAsync(Ct);
    }

    private static async Task AssertLedgerAsync(IServiceProvider provider, Guid id, bool held, decimal spent)
    {
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var entry = await db.Set<PlatformClassificationOperation>().AsNoTracking().SingleAsync(row => row.OperationId == id, Ct);
        Assert.True(entry.Claimed);
        Assert.Equal(held ? null : spent, entry.Charge);
        Assert.Equal(held ? null : Network.Generation, entry.Reference);
        var periods = await db.Set<PlatformClassificationPeriod>().AsNoTracking().ToListAsync(Ct);
        Assert.Equal(2, periods.Count);
        Assert.All(periods, period =>
        {
            Assert.Equal(held ? entry.Maximum : 0m, period.Held);
            Assert.Equal(spent, period.Spent);
        });
    }

    // Solo tipo, título, detalle y opciones. Nada que identifique a la persona, la organización o el pedido.
    private static void AssertMinimal(string body, Guid tenant, Guid id, string email)
    {
        foreach (var value in new[] { tenant.ToString(), id.ToString(), email, "Organización Reservada", "lucia@example.test",
            "4444-5555", "cliente-prueba", Network.Key })
            Assert.DoesNotContain(value, body, StringComparison.OrdinalIgnoreCase);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal(["max_tokens", "messages", "model", "provider", "reasoning", "stream"],
            root.EnumerateObject().Select(item => item.Name).Order(StringComparer.Ordinal));
        var provider = root.GetProperty("provider");
        Assert.Equal("deny", provider.GetProperty("data_collection").GetString());
        Assert.False(provider.GetProperty("allow_fallbacks").GetBoolean());
        Assert.True(provider.GetProperty("max_price").GetProperty("prompt").GetDecimal() > 0);
        using var data = JsonDocument.Parse(root.GetProperty("messages")[1].GetProperty("content").GetString()!);
        Assert.Equal(["components", "detail", "priorities", "title", "type"],
            data.RootElement.EnumerateObject().Select(item => item.Name).Order(StringComparer.Ordinal));
        Assert.Equal("No entro con […] ni con […]", data.RootElement.GetProperty("title").GetString());
    }

    /// <summary>Jira y OpenRouter simulados en el borde HTTP. Cualquier otra dirección falla.</summary>
    private sealed class Network : IDisposable
    {
        internal const string Site = "https://equipo-ficticio.atlassian.net";
        internal const string Key = "openrouter-ficticia-de-prueba";
        private const string Generations = "gen-ficticia-";
        internal const string Generation = Generations + "1";
        private readonly Lock gate = new();
        private readonly List<JsonElement> tickets = [];
        internal List<string> Questions { get; } = [];
        internal bool Down { get; set; }
        internal decimal? Cost { get; set; }
        /// <summary>La clave que acepta la cuenta. Cambia al renovarla.</summary>
        internal string Accepted { get; set; } = Key;
        /// <summary>La cuenta conectada es otra: no conoce las consultas de la anterior.</summary>
        internal bool OtherAccount { get; set; }
        internal HttpStatusCode? Refusal { get; set; }
        /// <summary>Lo que pasa mientras el servicio externo todavía no contestó.</summary>
        internal Func<Uri, Task>? Before { get; set; }
        /// <summary>Los campos del alta. Sin ninguno, Jira no deja leerla.</summary>
        internal object[] Fields { get; set; } = [Field("components", 1), Field("priority", 1)];
        /// <summary>Los de una mejora, si son distintos.</summary>
        internal object[]? ImprovementFields { get; set; }
        internal int Tickets => tickets.Count;
        internal JsonElement LastTicket => tickets[^1];

        internal HttpMessageHandler Handler() => new Wire(this);

        public void Dispose() { }

        private async Task<HttpResponseMessage> RespondAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            var uri = request.RequestUri!;
            if (Before is { } before) await before(uri);
            lock (gate)
            {
                if (uri.Host == "openrouter.ai")
                {
                    Assert.Equal("Bearer " + Accepted, request.Headers.Authorization?.ToString());
                    return Provider(uri, body);
                }

                Assert.Equal(Site, uri.GetLeftPart(UriPartial.Authority));
                return Tracker(request.Method, uri, body);
            }
        }

        private HttpResponseMessage Provider(Uri uri, string body)
        {
            switch (uri.AbsolutePath)
            {
                case "/api/v1/key":
                    return Ok(new { data = new { is_management_key = false, expires_at = (string?)null } });
                case "/api/v1/generation":
                    var known = uri.Query["?id=".Length..];
                    Assert.StartsWith(Generations, known, StringComparison.Ordinal);
                    return Cost is { } cost && !OtherAccount ? Ok(new { data = new { id = known, total_cost = cost, is_byok = false } })
                        : new HttpResponseMessage(HttpStatusCode.NotFound);
                case "/api/v1/chat/completions":
                    Questions.Add(body);
                    if (Down) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                    if (Refusal is { } refusal) return new HttpResponseMessage(refusal) { Content = JsonContent.Create(new { error = new { } }) };
                    var message = new { role = "assistant", content = $"```json\n{{{Choose(body)}}}\n```" };
                    return Ok(new
                    {
                        id = Generations + Questions.Count,
                        model = "anthropic/claude-5.5-haiku-20261015",
                        usage = new { cost = 99m },
                        choices = new[] { new { finish_reason = "stop", message } },
                    });
                default:
                    throw new InvalidOperationException(uri.AbsolutePath);
            }
        }

        // Elige una opción de cada lista que le mandan, como haría el modelo.
        private static string Choose(string body)
        {
            using var question = JsonDocument.Parse(body);
            using var data = JsonDocument.Parse(question.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
            return string.Join(',', new[] { ("priorities", "\"priorityId\":\"2\""), ("components", "\"componentId\":\"31\"") }
                .Where(item => data.RootElement.TryGetProperty(item.Item1, out _)).Select(item => item.Item2));
        }

        private HttpResponseMessage Tracker(HttpMethod method, Uri uri, string body)
        {
            var path = uri.AbsolutePath;
            if (method == HttpMethod.Post && path == "/rest/api/3/issue")
            {
                using var json = JsonDocument.Parse(body);
                tickets.Add(json.RootElement.GetProperty("fields").Clone());
                var number = 100 + tickets.Count;
                return Ok(new { id = $"{number}", key = $"SOP-{number}", self = $"{Site}/rest/api/3/issue/{number}" }, HttpStatusCode.Created);
            }

            Assert.Equal(HttpMethod.Get, method);
            if (path == "/rest/api/3/myself") return Ok(new { accountId = "cuenta-ficticia", active = true });
            if (path == "/rest/api/3/mypermissions")
                return Ok(new
                {
                    permissions = new[] { "BROWSE_PROJECTS", "CREATE_ISSUES", "ADD_COMMENTS", "TRANSITION_ISSUES" }
                        .ToDictionary(name => name, _ => new { havePermission = true }),
                });
            if (path.StartsWith("/rest/api/3/issue/createmeta/SOP/issuetypes/", StringComparison.Ordinal))
            {
                var fields = path.EndsWith("/2", StringComparison.Ordinal) ? ImprovementFields ?? Fields : Fields;
                return fields.Length == 0 ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : Ok(new { startAt = 0, total = fields.Length, maxResults = 100, fields });
            }
            return path == "/rest/api/3/priority/2"
                ? Ok(new { id = "2", name = "Alta", description = "Un bloqueo" })
                : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        private static HttpResponseMessage Ok(object data, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = JsonContent.Create(data, data.GetType()) };

        private sealed class Wire(Network net) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                net.RespondAsync(request, cancellationToken);
        }
    }
}
