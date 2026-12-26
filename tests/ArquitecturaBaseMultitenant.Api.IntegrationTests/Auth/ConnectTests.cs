using System.Net;
using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Auth;

/// <summary>
/// Comprueba el protocolo de autorización: PKCE, sesión de navegador y retorno al acceso elegido. Incluye
/// respuestas ante sesiones ausentes o membresías inactivas.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class ConnectTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("")]
    [InlineData("&code_challenge=AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA&code_challenge_method=plain")]
    public async Task Authorize_rejects_missing_or_plain_pkce(string pkceQuery)
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var path = "/connect/authorize?client_id=web&response_type=code" +
            "&redirect_uri=https%3A%2F%2Flocalhost%3A5174%2Fauth%2Fcallback" +
            "&scope=openid%20profile%20email%20api&access=consumer" + pkceQuery;

        using var response = await client.GetAsync(path, Ct);

        var result = response.Headers.Location?.ToString() ??
            await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("invalid_request", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/login", result, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("consumer", "/login")]
    [InlineData("business", "/login/empresa")]
    public async Task Authorize_without_cookie_preserves_the_selected_access_and_original_request(
        string access, string loginPath)
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        using var response = await client.GetAsync(AuthorizePath(access), Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.ToString();
        Assert.NotNull(location);
        Assert.StartsWith(loginPath + "?returnUrl=", location, StringComparison.Ordinal);
        var decoded = Uri.UnescapeDataString(location);
        Assert.Contains("/connect/authorize?", decoded, StringComparison.Ordinal);
        Assert.Contains("access=", decoded, StringComparison.Ordinal);
        Assert.Contains(access, decoded, StringComparison.Ordinal);
        Assert.Contains("client_id=web", decoded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Silent_authorize_without_cookie_returns_login_required_without_opening_the_login_page()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        using var response = await client.GetAsync(AuthorizePath("business") + "&prompt=none", Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("error=login_required", response.Headers.Location?.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("/login", response.Headers.Location?.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "Tenancy.Access.NotMember")]
    [InlineData(true, "Tenancy.Tenant.PendingApproval")]
    public async Task Rejected_business_authorization_preserves_the_domain_error_and_state_without_granting_business(
        bool pendingOrganization, string expectedCode)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        const string organizationName = "Empresa en revisión & Sur";
        if (pendingOrganization)
        {
            var organization = Tenant.CreateBusiness(organizationName, requiresApproval: true);
            await using var scope = factory.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(organization.Id);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<TenantSpaceProvisioner>().Stage(organization,
                    TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [account.UserId], account.UserId);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        foreach (var prompt in new[] { "", "&prompt=none" })
        {
            var state = Guid.NewGuid().ToString("N");
            using var denied = await client.GetAsync(AuthorizePath("business") + "&state=" + state + prompt, Ct);
            Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
            var location = denied.Headers.Location;
            Assert.NotNull(location);
            Assert.Equal("/auth/callback", location.AbsolutePath);
            var parameters = QueryHelpers.ParseQuery(location.Query);
            Assert.Equal("access_denied", parameters["error"].ToString());
            Assert.Equal(pendingOrganization ? expectedCode + "|" + Uri.EscapeDataString(organizationName) : expectedCode,
                parameters["error_description"].ToString());
            Assert.Equal(state, parameters["state"].ToString());
            Assert.False(parameters.ContainsKey("code"));
            Assert.False(parameters.ContainsKey("access_token"));
            Assert.False(parameters.ContainsKey("id_token"));
        }

        using var profile = await client.GetAsync("/api/me", Ct);
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        using var body = await profile.Content.ReadFromJsonAsync<System.Text.Json.JsonDocument>(Ct);
        Assert.Equal(account.UserId, body!.RootElement.GetProperty("id").GetGuid());
        Assert.Equal("consumer", body.RootElement.GetProperty("access").GetString());
        Assert.Empty(body.RootElement.GetProperty("effectivePermissions").GetProperty("organization").EnumerateArray());
        Assert.Empty(body.RootElement.GetProperty("effectivePermissions").GetProperty("platform").EnumerateArray());
    }

    /// <summary>E10-H, K1: con el registro real no hay traslados, así que el token de empresa no cambia y nadie queda afuera.</summary>
    [Fact]
    public async Task Business_session_carries_no_tenant_revision_while_every_organization_shares_the_database()
    {
        using var browser = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, browser, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, account, "Organización de siempre", Ct);

        var session = await EnteredSession.EnterAsync(factory, browser, "business", tenantId, Ct);

        Assert.Null(session.TenantRevision);
        using var home = await session.Client.GetAsync("/api/home", Ct);
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        Assert.Null((await session.RenewAsync(factory, Ct)).TenantRevision);
    }

    [Fact]
    public async Task Cookie_session_with_inactive_business_returns_the_specific_state_and_name()
    {
        var email = $"ana-connect-{Guid.NewGuid():N}@example.test";
        await using var isolatedFactory = new ApiFactory();
        await isolatedFactory.InitializeAsync();
        using var host = isolatedFactory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Email:Delivery", "PickupDirectory");
            builder.UseSetting("Authentication:Google:ClientId", "");
        });
        await SampleAccountsFixture.SeedAsync(host.Services, email, Ct);
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        using var requested = await PostOnceAsync(client, "/api/auth/login-code", new { email });
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await ReadPickupCodeAsync(host.Services, email);
        using var verified = await PostOnceAsync(client, "/api/auth/login-code/verify",
            new { email, code, returnUrl = AuthorizePath("business") });
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.Contains(verified.Headers.GetValues("Set-Cookie"),
            cookie => cookie.Contains("Identity.Application", StringComparison.Ordinal));

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var method = await services.GetRequiredService<IUserLookup>()
                .FindMethodAsync(LoginMethodType.Email, email, Ct);
            Assert.NotNull(method);
            var context = services.GetRequiredService<ApplicationDbContext>();
            var tenantId = await context.Tenants.AsNoTracking()
                .Where(tenant => tenant.Name == "Empresa A" && tenant.Kind == TenantKind.Business)
                .Select(tenant => tenant.Id).SingleAsync(Ct);
            using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var deactivated = await services.GetRequiredService<IUnitOfWork>()
                .ExecuteInTransactionAsync(async ct =>
                {
                    var member = await context.Members.SingleAsync(item => item.UserId == method.UserId, ct);
                    return member.Deactivate();
                }, CommitPolicy.OnSuccess, Ct);
            Assert.True(deactivated.IsSuccess);
        }

        using var denied = await client.GetAsync(AuthorizePath("business"), Ct);
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        var location = denied.Headers.Location;
        Assert.NotNull(location);
        var parameters = QueryHelpers.ParseQuery(location.Query);
        Assert.Equal("access_denied", parameters["error"].ToString());
        Assert.Equal("Tenancy.Member.Inactive|Empresa%20A", parameters["error_description"].ToString());
        Assert.False(parameters.ContainsKey("code"));
    }

    [Fact]
    public async Task Cookie_session_cannot_escalate_to_platform_or_select_a_foreign_tenant()
    {
        var email = $"ana-invalid-access-{Guid.NewGuid():N}@example.test";
        await using var isolatedFactory = new ApiFactory();
        await isolatedFactory.InitializeAsync();
        using var host = isolatedFactory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Email:Delivery", "PickupDirectory");
            builder.UseSetting("Authentication:Google:ClientId", "");
        });
        await SampleAccountsFixture.SeedAsync(host.Services, email, Ct);
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        using var requested = await PostOnceAsync(client, "/api/auth/login-code", new { email });
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await ReadPickupCodeAsync(host.Services, email);
        using var verified = await PostOnceAsync(client, "/api/auth/login-code/verify",
            new { email, code, returnUrl = AuthorizePath("business") });
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);

        var foreignTenant = Guid.CreateVersion7();
        using (var platformDoor = await client.GetAsync(AuthorizePath("platform"), Ct))
            Assert.StartsWith("/login?returnUrl=", platformDoor.Headers.Location!.OriginalString, StringComparison.Ordinal);
        foreach (var path in new[]
        {
            AuthorizePath("business") + "&tenant=" + foreignTenant.ToString("D"),
            AuthorizePath("consumer") + "&tenant=" + foreignTenant.ToString("D"),
        })
        {
            using var denied = await client.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
            var location = denied.Headers.Location;
            Assert.NotNull(location);
            var parameters = QueryHelpers.ParseQuery(location.Query);
            Assert.Equal("access_denied", parameters["error"].ToString());
            Assert.False(parameters.ContainsKey("code"));
        }
    }

    private static async Task<HttpResponseMessage> PostOnceAsync(HttpClient client, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    private static Task<string> ReadPickupCodeAsync(IServiceProvider provider, string email) =>
        PickupCodeReader.ReadAsync(provider, email, Ct);

    /// <summary>«Otro acceso» (base de la 12): el destino del link sigue al ingreso solo si es del acceso elegido.</summary>
    [Theory]
    [InlineData("business", "/org/usuarios?estado=Inactive", true)]
    [InlineData("consumer", "/cuenta", true)]
    [InlineData("business", "/cuenta", false)]
    [InlineData("consumer", "/org/usuarios", false)]
    [InlineData("business", "https://evil.example/org", false)]
    [InlineData("business", "//evil.example/org", false)]
    public async Task Authorize_without_cookie_carries_only_a_return_of_the_chosen_access(string access, string returnTo,
        bool carried)
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        using var response = await client.GetAsync(AuthorizePath(access) + "&returnTo=" + Uri.EscapeDataString(returnTo), Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.StartsWith((access == "business" ? "/login/empresa" : "/login") + "?returnUrl=", location, StringComparison.Ordinal);
        var resumed = QueryHelpers.ParseQuery(new Uri(new Uri("https://localhost"),
            QueryHelpers.ParseQuery(new Uri(new Uri("https://localhost"), location).Query)["returnUrl"].ToString()).Query);
        Assert.Equal(access, resumed["access"].ToString());
        Assert.Equal(carried, resumed.ContainsKey("returnTo"));
        if (carried) Assert.Equal(returnTo, resumed["returnTo"].ToString());
    }

    [Fact]
    public async Task Authorize_concurrent_with_session_revocation_creates_no_authorization_and_clears_cookie()
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<Domain.Auditing.SecurityEvent>()
            .Any(entry => entry.Entity.Type == Domain.Auditing.SecurityEventType.AccountSessionsRevoked));
        await using var host = factory.WithWebHostBuilder(hold.Install);
        using var platform = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var operatorAccount = await AccountJourney.RegisterAsync(host, platform, Ct);
        await PlatformOperators.GrantAsync(host.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);

        using var person = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var account = await AccountJourney.RegisterAsync(host, person, Ct);

        var (revokedTask, authorizeTask) = await hold.RaceAsync<HttpResponseMessage>(host.Services,
            () => PlatformJourney.PostAsync(platform, $"/api/platform/accounts/{account.UserId:D}/revoke-sessions",
                new { reason = "Cierre concurrente" }, Ct),
            () => person.GetAsync(AuthorizePath("consumer"), Ct), Ct);
        using var revoked = await revokedTask;
        using var authorize = await authorizeTask;

        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        Assert.True(hold.SecondWaited, "El segundo pedido de authorize debe esperar el lock de la cuenta que cierra sesiones.");
        Assert.Equal(HttpStatusCode.Redirect, authorize.StatusCode);
        var location = authorize.Headers.Location?.OriginalString;
        Assert.NotNull(location);
        Assert.StartsWith("/login?returnUrl=", location, StringComparison.Ordinal);
        Assert.DoesNotContain("code=", location, StringComparison.Ordinal);
        var setCookies = authorize.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];
        Assert.Contains(setCookies, value => value.StartsWith(".AspNetCore.Identity.Application=;", StringComparison.Ordinal));

        await using var scope = host.Services.CreateAsyncScope();
        var authorizations = scope.ServiceProvider.GetRequiredService<OpenIddict.Abstractions.IOpenIddictAuthorizationManager>();
        var validCount = 0;
        await foreach (var item in authorizations.FindBySubjectAsync(account.UserId.ToString("D"), Ct))
        {
            if (await authorizations.HasStatusAsync(item, OpenIddict.Abstractions.OpenIddictConstants.Statuses.Valid, Ct))
                validCount++;
        }
        Assert.Equal(0, validCount);
    }

    [Fact]
    public async Task Authorize_concurrent_with_organization_suspension_creates_no_authorization()
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<Domain.Auditing.SecurityEvent>()
            .Any(entry => entry.Entity.Type == Domain.Auditing.SecurityEventType.OrganizationSuspended));
        await using var host = factory.WithWebHostBuilder(hold.Install);
        using var platform = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var operatorAccount = await AccountJourney.RegisterAsync(host, platform, Ct);
        await PlatformOperators.GrantAsync(host.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);

        using var owner = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var account = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, account, "Suspend Concurrent " + Guid.NewGuid().ToString("N"), Ct);

        uint tenantVersion;
        await using (var versionScope = host.Services.CreateAsyncScope())
        {
            tenantVersion = await versionScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Tenants
                .Where(row => row.Id == tenantId).Select(row => row.Version).SingleAsync(Ct);
        }

        var (suspendedTask, authorizeTask) = await hold.RaceAsync<HttpResponseMessage>(host.Services,
            () => PlatformJourney.PostAsync(platform, $"/api/platform/tenants/{tenantId:D}/suspend",
                new { version = tenantVersion, reason = "Suspensión concurrente" }, Ct),
            () => owner.GetAsync(AuthorizePath("business"), Ct), Ct);
        using var suspended = await suspendedTask;
        using var authorize = await authorizeTask;

        Assert.Equal(HttpStatusCode.OK, suspended.StatusCode);
        Assert.True(hold.SecondWaited, "El segundo pedido de authorize debe esperar el lock de la organización que se suspende.");
        Assert.Equal(HttpStatusCode.Redirect, authorize.StatusCode);
        var parameters = QueryHelpers.ParseQuery(authorize.Headers.Location!.Query);
        Assert.Equal("access_denied", parameters["error"].ToString());
        Assert.Equal(TenantErrors.SuspendedCode, parameters["error_description"].ToString());
        Assert.False(parameters.ContainsKey("code"));

        await using var scope = host.Services.CreateAsyncScope();
        var authorizations = scope.ServiceProvider.GetRequiredService<OpenIddict.Abstractions.IOpenIddictAuthorizationManager>();
        var businessValidCount = 0;
        await foreach (var item in authorizations.FindBySubjectAsync(account.UserId.ToString("D"), Ct))
        {
            if (!await authorizations.HasStatusAsync(item, OpenIddict.Abstractions.OpenIddictConstants.Statuses.Valid, Ct))
                continue;
            var properties = await authorizations.GetPropertiesAsync(item, Ct);
            if (properties.TryGetValue("tenant_id", out var tenantProp)
                && string.Equals(tenantProp.GetString(), tenantId.ToString("D"), StringComparison.OrdinalIgnoreCase))
            {
                businessValidCount++;
            }
        }
        Assert.Equal(0, businessValidCount);
    }

    private static string AuthorizePath(string access) =>
        "/connect/authorize?client_id=web&response_type=code" +
        "&redirect_uri=https%3A%2F%2Flocalhost%3A5174%2Fauth%2Fcallback" +
        "&scope=openid%20profile%20email%20api" +
        "&code_challenge=AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "&code_challenge_method=S256&access=" + access;
}
