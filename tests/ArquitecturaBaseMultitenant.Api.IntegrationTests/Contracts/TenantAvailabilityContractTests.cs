using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Api.Uploads;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>
/// Lo que publica el contrato de una organización que no está disponible (E10-H, K1) es lo que la Api responde: las rutas que
/// rechazan de verdad son las que lo declaran, y el front lee ejemplos de una corrida real.
/// </summary>
[Collection(SimulatedAvailabilityGroup.Name)]
public sealed partial class TenantAvailabilityContractTests(SimulatedAvailabilityHost api)
{
    private static readonly string[] Codes = [TenantErrors.MaintenanceCode, TenantErrors.ReloadRequiredCode, TenantErrors.DataUnavailableCode];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_business_route_rejects_without_doing_anything_and_the_contract_declares_exactly_those()
    {
        const string name = "Pausada SRL";
        var owner = await api.OwnerAsync(name, Ct);
        await EnableEveryModuleAsync(owner.TenantId);
        var companyId = await OrganizationJourney.CreateCompanyAsync(owner.Client, "Empresa propia", Ct);
        var reservations = await ReservationsAsync(owner.TenantId);
        Assert.NotEqual(0, reservations);
        api.Availability.Set(owner.TenantId, TenantAvailabilityState.Maintenance);

        var routes = Routes(companyId).ToArray();
        var rejected = new List<string>();
        var answers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var route in routes)
        {
            using var response = await SendAsync(owner.Client, route);
            if (response.StatusCode != HttpStatusCode.ServiceUnavailable) continue;
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            Assert.Null(response.Headers.RetryAfter);
            var problem = (await response.Content.ReadFromJsonAsync<JsonObject>(Ct))!;
            Assert.False(string.IsNullOrWhiteSpace(problem["traceId"]?.GetValue<string>()));
            problem.Remove("traceId");
            answers.Add(problem.ToJsonString());
            rejected.Add(route.Key);
        }

        var answer = JsonNode.Parse(Assert.Single(answers))!;
        Assert.Equal(TenantErrors.MaintenanceCode, answer["code"]!.GetValue<string>());
        Assert.Equal(name, answer["organizationName"]!.GetValue<string>());
        Assert.Equal(owner.TenantId, answer["tenantId"]!.GetValue<Guid>());
        var declared = DeclaredInContract().ToArray();
        Assert.True(declared.ToHashSet().SetEquals(rejected),
            "Rechazan sin declararlo:\n" + string.Join('\n', rejected.Except(declared))
            + "\nLo declaran y no rechazan:\n" + string.Join('\n', declared.Except(rejected)));

        Assert.Equal(reservations, await ReservationsAsync(owner.TenantId));
        Assert.DoesNotContain(owner.Account.UserId, api.SlotHolders);
        // Que nadie haya pedido un lugar de subida no fue casualidad: sin el mantenimiento, los mismos pedidos lo piden. Las rutas que
        // lo piden son de módulos quitables, así que puede no haber ninguna.
        api.Availability.Set(owner.TenantId, TenantAvailabilityState.Available);
        var uploads = routes.Where(route => route.TakesUploadSlot).ToArray();
        foreach (var upload in uploads) (await SendAsync(owner.Client, upload)).Dispose();
        Assert.Equal(uploads.Length > 0, api.SlotHolders.Contains(owner.Account.UserId));
    }

    [Fact]
    public async Task Examples_for_the_front_come_from_a_real_run()
    {
        var owner = await api.OwnerAsync("Organización de ejemplo", Ct);
        using var created = await AccountJourney.PostAsync(owner.Client, "/api/roles", Role("Encargado"), Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var path = $"/api/roles/{await created.Content.ReadFromJsonAsync<Guid>(Ct):D}";
        var examples = new ContractExampleRecorder("organization-availability.json");

        api.Availability.Set(owner.TenantId, TenantAvailabilityState.Maintenance);
        await RecordAsync("Organización en mantenimiento", TenantErrors.MaintenanceCode);
        api.Availability.Set(owner.TenantId, TenantAvailabilityState.DataUnavailable);
        await RecordAsync("Organización sin acceso a sus datos", TenantErrors.DataUnavailableCode);
        api.Availability.Reopen(owner.TenantId);
        await RecordAsync("Sesión de antes del mantenimiento", TenantErrors.ReloadRequiredCode);
        examples.Publish();

        async Task RecordAsync(string situation, string code)
        {
            foreach (var (culture, language) in new[] { ("es-AR", "español"), ("en-US", "inglés") })
                foreach (var (method, action) in new[] { (HttpMethod.Get, "al leer"), (HttpMethod.Put, "al guardar") })
                {
                    using var request = new HttpRequestMessage(method, path);
                    request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(culture));
                    if (method == HttpMethod.Put) request.Content = JsonContent.Create(Role("Encargada"));
                    using var response = await owner.Client.SendAsync(request, Ct);
                    var body = await examples.RecordAsync($"{situation}, {action}, en {language}", method.Method, "/api/roles/{id}", response, Ct);
                    Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
                    Assert.Equal(code, body.GetProperty("code").GetString());
                }
        }
    }

    private static object Role(string name) => new
    {
        name,
        description = (string?)null,
        scope = nameof(RoleScope.Organization),
        companyId = (Guid?)null,
        permissions = new[] { Permissions.Roles.Read },
    };

    /// <summary>Las operaciones que declaran alguno de los tres errores; la que declara uno los declara todos, con sus ejemplos.</summary>
    private static IEnumerable<string> DeclaredInContract()
    {
        var contract = JsonNode.Parse(File.ReadAllText(Path.Combine(ContractExampleRecorder.RepositoryRoot(), "docs", "contracts", "openapi.json")))!;
        foreach (var (path, operations) in contract["paths"]!.AsObject())
            foreach (var (method, operation) in operations!.AsObject())
            {
                var declared = operation is JsonObject && operation["x-error-codes"] is JsonArray errors
                    ? errors.Where(error => Codes.Contains(error!["code"]!.GetValue<string>())).ToArray() : [];
                if (declared.Length == 0) continue;
                Assert.Equal(Codes, declared.Select(error => error!["code"]!.GetValue<string>()));
                Assert.All(declared, error => Assert.Equal(503, error!["status"]!.GetValue<int>()));
                var unavailable = operation!["responses"]!["503"]!;
                // Ninguno de los tres dice cuánto falta. Si la operación anuncia el encabezado, es por otro error.
                if (unavailable["headers"]?["Retry-After"] is { } retryAfter)
                    Assert.StartsWith("Opcional", retryAfter["description"]!.GetValue<string>(), StringComparison.Ordinal);
                var examples = unavailable["content"]!["application/problem+json"]!["examples"]!;
                foreach (var example in Codes.SelectMany(code => new[] { "es", "en" }, (code, language) => examples[$"{code}.{language}"]!["value"]!))
                {
                    Assert.NotEmpty(example["organizationName"]!.GetValue<string>());
                    Assert.NotEmpty(example["tenantId"]!.GetValue<string>());
                }
                yield return $"{method.ToUpperInvariant()} {path}";
            }
    }

    /// <summary>Toda ruta de la API que pide una sesión, también las de los módulos instalados, con la empresa propia en su lugar.</summary>
    private IEnumerable<ApiRoute> Routes(Guid companyId) =>
        from endpoint in api.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        let template = endpoint.RoutePattern.RawText!.Trim('/')
        where template.StartsWith("api/", StringComparison.Ordinal) && endpoint.Metadata.GetMetadata<AccessAttribute>() is not null
        from method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods
        select new ApiRoute(new HttpMethod(method), "/" + RouteParameter().Replace(template, "{$1}"),
            "/" + RouteParameter().Replace(template, parameter => parameter.Groups[1].Value == "companyId" ? companyId.ToString("D")
                : parameter.Value.Contains(":guid", StringComparison.Ordinal) ? Guid.NewGuid().ToString("D") : "1"),
            endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.ContentTypes.Any(type => type.StartsWith("multipart/", StringComparison.Ordinal)) == true,
            endpoint.Metadata.GetMetadata<UploadSlotAttribute>() is not null);

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, ApiRoute route)
    {
        using var request = new HttpRequestMessage(route.Method, route.Path);
        if (route.IsMultipart) request.Content = new MultipartFormDataContent();
        else if (route.Method != HttpMethod.Get) request.Content = JsonContent.Create(new { });
        if (route.Method == HttpMethod.Post) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);
    }

    private async Task<int> ReservationsAsync(Guid tenantId)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<IdempotencyKey>().CountAsync(row => row.TenantId == tenantId, Ct);
    }

    private async Task EnableEveryModuleAsync(Guid tenantId)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var features = services.GetRequiredService<ITenantFeatureRepository>();
            foreach (var module in services.GetRequiredService<IFeatureCatalog>().All.Where(module => module.Supports(TenantKind.Business)))
                features.Add(TenantFeature.Create(tenantId, module.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                tenantId, "Todos los módulos, para la prueba", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    [GeneratedRegex(@"\{(\w+)[^}]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex RouteParameter();

    private sealed record ApiRoute(HttpMethod Method, string Template, string Path, bool IsMultipart, bool TakesUploadSlot)
    {
        internal string Key => $"{Method.Method} {Template}";
    }
}
