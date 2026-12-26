using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// A quién alcanza el mantenimiento de una organización y a quién no (E10-H, K1), con un estado simulado. Lo demás de la
/// aplicación sigue, quien no puede entrar recibe lo de siempre sin enterarse y una escritura rechazada no gasta su clave. Que
/// alcance a todas las rutas de empresa lo comprueba <c>TenantAvailabilityContractTests</c>.
/// </summary>
[Collection(SimulatedAvailabilityGroup.Name)]
public sealed class TenantAvailabilityTests(SimulatedAvailabilityHost api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Everything_outside_the_business_access_of_that_organization_goes_on()
    {
        var owner = await api.OwnerAsync("Pausada SRL", Ct);
        var otherId = await OrganizationJourney.StageAsync(api.Factory, owner.Account, "Vecina SRL", Ct);
        var slug = await PublishSiteAsync(owner.Client);
        api.Availability.Set(owner.TenantId, TenantAvailabilityState.Maintenance);
        using (var home = await owner.Client.GetAsync("/api/home", Ct)) Assert.Equal(HttpStatusCode.ServiceUnavailable, home.StatusCode);

        // La misma sesión sigue leyendo el menú de perfiles y lo que no necesita organización.
        foreach (var path in new[] { "/api/me", "/api/reference-data/currencies", "/api/legal/terms" }) await ReadAsync(owner.Client, path);

        // Se puede volver a ingresar en ella, pasar a Personal y pasar a otra organización, donde también se guarda.
        var again = await api.EnterAsync(owner.Browser, "business", owner.TenantId, Ct);
        var me = await ReadAsync(again.Client, "/api/me");
        Assert.Equal(owner.TenantId, me["activeTenantId"]!.GetValue<Guid>());
        Assert.Equal(2, me["organizations"]!.AsArray().Count);
        var personal = await api.EnterAsync(owner.Browser, "consumer", null, Ct);
        await ReadAsync(personal.Client, "/api/me/login-methods");
        var other = await api.EnterAsync(owner.Browser, "business", otherId, Ct);
        await ReadAsync(other.Client, "/api/home");
        await CreateRoleAsync(other.Client, "Encargado");

        using var newcomer = await SignInWithCodeAsync(owner.TenantId);
        Assert.Equal(owner.TenantId, (await ReadAsync(newcomer, "/api/me"))["activeTenantId"]!.GetValue<Guid>());

        using var platform = api.Client();
        var account = await AccountJourney.RegisterAsync(api.Factory, platform, Ct);
        await PlatformOperators.GrantAsync(api.Factory.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);
        await ReadAsync(platform, $"/api/platform/tenants/{owner.TenantId:D}");

        using var site = api.Client($"https://{slug}.localhost:5174");
        site.DefaultRequestHeaders.Authorization = owner.Client.DefaultRequestHeaders.Authorization;
        await ReadAsync(site, "/api/public-site");
    }

    [Fact]
    public async Task Whoever_cannot_enter_gets_the_answer_of_always_and_never_learns_about_the_maintenance()
    {
        const string name = "Taller Reservado";
        var owner = await api.OwnerAsync(name, Ct);
        var neighbor = await api.OwnerAsync("Taller Vecino", Ct);
        var role = await CreateRoleAsync(owner.Client, "Encargado");
        var foreignCompany = await OrganizationJourney.CreateCompanyAsync(neighbor.Client, "Empresa vecina", Ct);
        using var anonymous = api.Client();
        var personal = await api.EnterAsync(owner.Browser, "consumer", null, Ct);
        using var colleague = api.Client();
        var member = await AccountJourney.RegisterAsync(api.Factory, colleague, Ct);
        await OrganizationJourney.AddActiveMemberAsync(api.Factory, owner.TenantId, member.UserId, Ct);
        await AccountJourney.AuthorizeAsync(colleague, "business", Ct, owner.TenantId);

        (HttpClient Client, string Path, HttpStatusCode Expected)[] cases =
        [
            (anonymous, "/api/home", HttpStatusCode.Unauthorized),
            (personal.Client, "/api/home", HttpStatusCode.Forbidden),
            (colleague, "/api/roles/paged", HttpStatusCode.Forbidden),
            (owner.Client, "/test/features/business", HttpStatusCode.NotFound),
            (owner.Client, $"/api/companies/{foreignCompany:D}/members/paged", HttpStatusCode.NotFound),
            (owner.Client, $"/api/companies/{Guid.NewGuid():D}/members/paged", HttpStatusCode.NotFound),
            // Desde otra organización, lo de la que está en mantenimiento no existe, igual que un id inventado.
            (neighbor.Client, $"/api/roles/{role:D}", HttpStatusCode.NotFound),
            (neighbor.Client, $"/api/roles/{Guid.NewGuid():D}", HttpStatusCode.NotFound),
        ];
        async Task<string[]> AnswersAsync()
        {
            var answers = new List<string>();
            foreach (var (client, path, expected) in cases) answers.Add(await RejectionAsync(client, HttpMethod.Get, path, expected));
            return [.. answers];
        }

        var before = await AnswersAsync();
        api.Availability.Set(owner.TenantId, TenantAvailabilityState.Maintenance);
        var during = await AnswersAsync();

        Assert.Equal(before, during);
        Assert.All(during, answer => Assert.DoesNotContain(name, answer, StringComparison.Ordinal));
        // Lo ajeno y lo inventado: primero las empresas, después los roles.
        Assert.Equal(during[4], during[5]);
        Assert.Equal(during[6], during[7]);
    }

    [Fact]
    public async Task An_own_a_foreign_and_an_invented_id_answer_exactly_the_same()
    {
        var owner = await api.OwnerAsync("Pausada SRL", Ct);
        var neighbor = await api.OwnerAsync("Vecina SRL", Ct);
        Guid[] ids = [await CreateRoleAsync(owner.Client, "Encargado"), await CreateRoleAsync(neighbor.Client, "Encargado"), Guid.NewGuid()];
        api.Availability.Set(owner.TenantId, TenantAvailabilityState.Maintenance);

        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Put, HttpMethod.Delete })
        {
            var answers = new List<string>();
            foreach (var id in ids)
                answers.Add(await RejectionAsync(owner.Client, method, $"/api/roles/{id:D}", HttpStatusCode.ServiceUnavailable));

            Assert.Contains(TenantErrors.MaintenanceCode, Assert.Single(answers.Distinct()), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_rejected_write_keeps_its_key_and_runs_once_when_the_person_enters_again()
    {
        var owner = await api.OwnerAsync("Pausada SRL", Ct);
        var key = Guid.NewGuid();

        api.Availability.Set(owner.TenantId, TenantAvailabilityState.Maintenance);
        using (var paused = await PostRoleAsync(owner.Client, "Encargado", key)) await AssertCodeAsync(paused, TenantErrors.MaintenanceCode);
        api.Availability.Reopen(owner.TenantId);
        using (var stale = await PostRoleAsync(owner.Client, "Encargado", key)) await AssertCodeAsync(stale, TenantErrors.ReloadRequiredCode);
        await using (var scope = api.Factory.Services.CreateAsyncScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<IdempotencyKey>().AnyAsync(row => row.Key == key, Ct));

        var again = await api.EnterAsync(owner.Browser, "business", owner.TenantId, Ct);
        using var created = await PostRoleAsync(again.Client, "Encargado", key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.False(created.Headers.Contains("Idempotent-Replayed"));
        using var repeated = await PostRoleAsync(again.Client, "Encargado", key);
        Assert.Equal(HttpStatusCode.Created, repeated.StatusCode);
        Assert.True(repeated.Headers.Contains("Idempotent-Replayed"));
        Assert.Single((await ReadAsync(again.Client, "/api/roles/paged?search=Encargado"))["items"]!.AsArray());
    }

    /// <summary>Alguien de la organización que nunca había ingresado: pide el código de su correo y entra con él.</summary>
    private async Task<HttpClient> SignInWithCodeAsync(Guid tenantId)
    {
        var email = Email.Create($"colega-{Guid.NewGuid():N}@example.test").Value;
        var userId = Guid.Empty;
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var users = services.GetRequiredService<IUserRepository>();
                userId = (await users.CreateAsync("Colega", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
                var method = LoginMethod.CreateEmail(userId, email);
                Assert.True(method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime).IsSuccess);
                Assert.True(method.MakePrimary().IsSuccess);
                services.GetRequiredService<ILoginMethodRepository>().Add(method);
                await users.SetPrimaryEmailAsync(userId, email, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        await OrganizationJourney.AddActiveMemberAsync(api.Factory, tenantId, userId, Ct);

        var browser = api.Client();
        using (var requested = await AccountJourney.PostAsync(browser, "/api/auth/login-code", new { email = email.Value }, Ct))
            Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await PickupCodeReader.ReadAsync(api.Factory.Services, email.Value, Ct);
        using (var verified = await AccountJourney.PostAsync(browser, "/api/auth/login-code/verify",
            new { email = email.Value, code, returnUrl = "/org", access = "business" }, Ct))
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        await AccountJourney.AuthorizeAsync(browser, "business", Ct, tenantId);
        return browser;
    }

    private static async Task<string> PublishSiteAsync(HttpClient client)
    {
        var slug = "pausada-" + Guid.NewGuid().ToString("N")[..12];
        using var saved = await client.PutAsJsonAsync("/api/organization/public-page",
            new { slug, name = "Pausada SRL", removeLogo = false, version = 0 }, Ct);
        using var published = await client.PostAsJsonAsync("/api/organization/public-page/publish",
            new { version = await SavedVersion.ReadAsync(saved, Ct) }, Ct);
        await SavedVersion.ReadAsync(published, Ct);
        return slug;
    }

    private static async Task<JsonNode> ReadAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {body}");
        return JsonNode.Parse(body)!;
    }

    /// <summary>El rechazo entero menos su <c>traceId</c>, que cambia en cada pedido: así se comparan dos.</summary>
    private static async Task<string> RejectionAsync(HttpClient client, HttpMethod method, string path, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(method, path);
        if (method != HttpMethod.Get) request.Content = JsonContent.Create(new { version = 1 });
        using var response = await client.SendAsync(request, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == expected, $"{method} {path}: {(int)response.StatusCode} {body}");
        var problem = JsonNode.Parse(body)!.AsObject();
        Assert.False(string.IsNullOrWhiteSpace(problem["traceId"]?.GetValue<string>()));
        problem.Remove("traceId");
        return problem.ToJsonString();
    }

    private static async Task AssertCodeAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonObject>(Ct))!["code"]!.GetValue<string>());
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name)
    {
        using var created = await PostRoleAsync(client, name, Guid.NewGuid());
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return await created.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private static async Task<HttpResponseMessage> PostRoleAsync(HttpClient client, string name, Guid key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/roles")
        {
            Content = JsonContent.Create(new
            {
                name,
                description = (string?)null,
                scope = nameof(RoleScope.Organization),
                companyId = (Guid?)null,
                permissions = new[] { Permissions.Roles.Read },
            }),
        };
        request.Headers.Add("Idempotency-Key", key.ToString("D"));
        return await client.SendAsync(request, Ct);
    }
}
