using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Dns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Auth;

/// <summary>
/// Recorre desafío, callback, cookie y emisión de tokens del ingreso con Google. Comprueba el retorno
/// correcto y la prueba protegida de una cuenta con baja pendiente.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class GoogleEndpointJourneyTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Verifier = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._~";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Account_link_callback_needs_no_extra_proof_but_keeps_the_expected_public_session(bool samePublicSession)
    {
        var identity = new FakeGoogleIdentity(Guid.NewGuid().ToString("N"), $"google-linked-{Guid.NewGuid():N}@example.test");
        using var host = HostWith(identity);
        using var client = Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        var bearer = client.DefaultRequestHeaders.Authorization;
        Guid[] before;
        await using (var scope = host.Services.CreateAsyncScope())
            before = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.Select(row => row.Id).ToArrayAsync(Ct);
        using var csrf = await client.GetAsync("/api/auth/external/google/antiforgery", Ct);
        using var token = await csrf.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/me/external/google");
        request.Headers.Add("RequestVerificationToken", token!.RootElement.GetProperty("requestToken").GetString());
        using var challenged = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Redirect, challenged.StatusCode);
        if (!samePublicSession)
        {
            await AccountJourney.RegisterAsync(host, client, Ct);
            client.DefaultRequestHeaders.Authorization = bearer;
        }
        using var callback = await client.GetAsync("/api/auth/external/callback", Ct);
        Assert.Equal(samePublicSession ? "/cuenta?google=linked" : "/cuenta?error=Auth.ExternalLogin.Failed", callback.Headers.Location?.ToString());
        await using var checkedScope = host.Services.CreateAsyncScope();
        var services = checkedScope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(samePublicSession, await db.LoginMethods.AnyAsync(row => row.UserId == account.UserId && row.Value == identity.Subject, Ct));
        var protector = services.GetRequiredService<IPayloadProtector>();
        var payloads = await db.OutboxMessages.Where(row => row.Channel == "email" && !before.Contains(row.Id)).Select(row => row.EncryptedPayload).ToArrayAsync(Ct);
        var notices = payloads.Where(payload => payload.Length > 0)
            .Select(payload => JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(payload))!)
            .Where(message => message.To == account.Email.Value).ToArray();
        if (samePublicSession) Assert.Contains("Google", Assert.Single(notices).TextBody, StringComparison.Ordinal);
        else Assert.Empty(notices);
    }

    [Fact]
    public async Task Invitation_Google_login_returns_without_provisioning_personal_space()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var identity = new FakeGoogleIdentity(Guid.NewGuid().ToString("N"), $"google-invited-{Guid.NewGuid():N}@example.test");
        using var host = HostWith(identity);
        Guid userId;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var created = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var user = await services.GetRequiredService<IUserRepository>().CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct);
                var method = ArquitecturaBaseMultitenant.Domain.Authentication.LoginMethod.CreateGoogle(user.Id, identity.Subject,
                    ArquitecturaBaseMultitenant.Domain.ValueObjects.Email.Create(identity.Email).Value);
                method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                Assert.True(method.MakePrimary().IsSuccess);
                services.GetRequiredService<ILoginMethodRepository>().Add(method);
                return ArquitecturaBaseMultitenant.Domain.Results.Result.Success(user.Id);
            }, CommitPolicy.OnSuccess, Ct);
            userId = created.Value;
        }
        using var client = Client(host);
        using var challenged = await client.GetAsync("/api/auth/external/google?returnUrl=%2Finvitacion", Ct);
        Assert.Equal(HttpStatusCode.Redirect, challenged.StatusCode);
        using var callback = await client.GetAsync("/api/auth/external/callback", Ct);
        Assert.Equal("/invitacion", callback.Headers.Location?.ToString());
        Assert.Contains(callback.Headers.GetValues("Set-Cookie"), value => value.Contains("Identity.Application", StringComparison.Ordinal));
        await using var checkedScope = host.Services.CreateAsyncScope();
        Assert.Empty(await checkedScope.ServiceProvider.GetRequiredService<IUserTenantAccessReader>().ListForUserAsync(userId, Ct));
    }

    [Theory]
    [InlineData("/invitacion?access=consumer")]
    [InlineData("/invitacion#token")]
    [InlineData("//other.test/invitacion")]
    public async Task Invitation_Google_login_rejects_altered_returns(string returnUrl)
    {
        using var host = HostWith(new FakeGoogleIdentity(Guid.NewGuid().ToString("N"), $"google-invalid-{Guid.NewGuid():N}@example.test"));
        using var client = Client(host);
        using var response = await client.GetAsync("/api/auth/external/google?returnUrl=" + Uri.EscapeDataString(returnUrl), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Invitation_Google_failure_preserves_the_cookie_only_login_return()
    {
        using var host = HostWith(new FakeGoogleIdentity(Guid.NewGuid().ToString("N"), $"google-unknown-{Guid.NewGuid():N}@example.test"));
        using var client = Client(host);
        using var challenge = await client.GetAsync("/api/auth/external/google?returnUrl=%2Finvitacion", Ct);
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        using var callback = await client.GetAsync("/api/auth/external/callback", Ct);
        Assert.Equal("/login?error=Auth.Google.AccountNotFound&returnUrl=%2Finvitacion", callback.Headers.Location?.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pending_Google_callback_keeps_ticket_in_secure_cookie_and_expires_it(bool invitation)
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var clock = new FakeTimeProvider(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        var identity = new FakeGoogleIdentity(Guid.NewGuid().ToString("N"), $"google-grace-{Guid.NewGuid():N}@example.test");
        using var host = HostWith(identity, clock);
        using var client = Client(host);
        using var challenged = await StartGoogleSignupAsync(client);
        using var registered = await client.GetAsync("/api/auth/external/callback", Ct);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var userId = await services.GetRequiredService<ApplicationDbContext>().LoginMethods
                .Where(row => row.Value == identity.Subject).Select(row => row.UserId).SingleAsync(Ct);
            var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
                ct => services.GetRequiredService<IUserRepository>().RequestDeletionAsync(userId,
                    "Prueba Google", clock.GetUtcNow().UtcDateTime, 30, ct), CommitPolicy.OnSuccess, Ct);
            Assert.True(result.IsSuccess);
        }
        var returnUrl = invitation ? "/invitacion" : AuthorizePath("business", WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier))));
        using var signIn = await client.GetAsync("/api/auth/external/google?access=business&returnUrl=" + Uri.EscapeDataString(returnUrl), Ct);
        using var callback = await client.GetAsync("/api/auth/external/callback", Ct);
        Assert.Equal(invitation ? "/login/empresa?error=Identity.Account.PendingDeletion&returnUrl=%2Finvitacion"
            : "/login/empresa?error=Identity.Account.PendingDeletion", callback.Headers.Location?.ToString());
        var cookie = Assert.Single(callback.Headers.GetValues("Set-Cookie"), value => value.StartsWith("MtPendingDeletion=", StringComparison.Ordinal));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Identity.Application", cookie, StringComparison.Ordinal);
        using var pending = await client.PostAsJsonAsync("/api/auth/deletion/pending", new { }, Ct);
        Assert.Equal(HttpStatusCode.OK, pending.StatusCode);
        using var body = await pending.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(returnUrl, body!.RootElement.GetProperty("returnUrl").GetString());
        Assert.False(string.IsNullOrEmpty(body.RootElement.GetProperty("cancelTicket").GetString()));
        clock.Advance(TimeSpan.FromMinutes(5));
        using var expired = await client.PostAsJsonAsync("/api/auth/deletion/pending", new { }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, expired.StatusCode);
    }

    [Fact]
    public async Task Google_signup_challenge_callback_cookie_and_consumer_token_reach_personal_me()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var identity = new FakeGoogleIdentity(Guid.NewGuid().ToString("N"),
            $"google-endpoint-{Guid.NewGuid():N}@example.test");
        using var host = HostWith(identity);
        using var client = Client(host);

        using var challenged = await StartGoogleSignupAsync(client);
        Assert.Equal(HttpStatusCode.Redirect, challenged.StatusCode);
        Assert.Equal("/api/auth/external/callback", challenged.Headers.Location?.ToString());
        Assert.Contains(challenged.Headers.GetValues("Set-Cookie"),
            cookie => cookie.Contains("Identity.External", StringComparison.Ordinal));

        // La query del callback no puede cambiar la aceptación ni la puerta guardadas en la cookie externa.
        using var callback = await client.GetAsync(
            "/api/auth/external/callback?acceptedTerms=false&access=business", Ct);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.StartsWith("/registro?google=complete", callback.Headers.Location?.ToString(),
            StringComparison.Ordinal);
        Assert.Contains(callback.Headers.GetValues("Set-Cookie"),
            cookie => cookie.Contains("Identity.Application", StringComparison.Ordinal));

        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));
        var authorize = AuthorizePath("consumer", challenge);
        using var authorized = await client.GetAsync(authorize, Ct);
        Assert.Equal(HttpStatusCode.Redirect, authorized.StatusCode);
        var code = QueryHelpers.ParseQuery(authorized.Headers.Location!.Query)["code"].ToString();
        Assert.NotEmpty(code);
        using var exchanged = await client.PostAsync("/connect/token", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["client_id"] = "web",
                ["redirect_uri"] = "https://localhost:5174/auth/callback",
                ["code_verifier"] = Verifier,
            }), Ct);
        Assert.Equal(HttpStatusCode.OK, exchanged.StatusCode);
        using var tokenBody = await exchanged.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        var accessToken = tokenBody!.RootElement.GetProperty("access_token").GetString();
        Assert.NotNull(accessToken);

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var me = await client.SendAsync(meRequest, Ct);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var account = await me.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal("consumer", account!.RootElement.GetProperty("access").GetString());
        Assert.True(account.RootElement.GetProperty("hasPersonalSpace").GetBoolean());
        Assert.NotEqual(Guid.Empty, account.RootElement.GetProperty("activeTenantId").GetGuid());
    }

    [Fact]
    public async Task Google_business_door_error_returns_to_business_login()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var identity = new FakeGoogleIdentity(Guid.NewGuid().ToString("N"),
            $"google-business-{Guid.NewGuid():N}@example.test");
        using var host = HostWith(identity);
        using var client = Client(host);
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));
        var returnUrl = AuthorizePath("business", challenge);

        using var challenged = await client.GetAsync(
            "/api/auth/external/google?access=business&returnUrl=" +
            Uri.EscapeDataString(returnUrl), Ct);
        Assert.Equal(HttpStatusCode.Redirect, challenged.StatusCode);
        Assert.Equal("/api/auth/external/callback", challenged.Headers.Location?.ToString());
        using var callback = await client.GetAsync(
            "/api/auth/external/callback?access=consumer&signup=true&acceptedTerms=true", Ct);

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal("/login/empresa?error=Auth.Google.AccountNotFound",
            callback.Headers.Location?.ToString());
        Assert.False(callback.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.Any(cookie => cookie.Contains("Identity.Application", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Google_callback_without_email_verified_claim_cannot_register()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var identity = new FakeGoogleIdentity(Guid.NewGuid().ToString("N"),
            $"google-unverified-{Guid.NewGuid():N}@example.test", EmailVerified: null);
        using var host = HostWith(identity);
        using var client = Client(host);

        using var challenged = await StartGoogleSignupAsync(client);
        Assert.Equal(HttpStatusCode.Redirect, challenged.StatusCode);

        using var callback = await client.GetAsync("/api/auth/external/callback", Ct);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal("/login?error=Auth.ExternalLogin.EmailNotVerified",
            callback.Headers.Location?.ToString());
        Assert.False(callback.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.Any(cookie => cookie.Contains("Identity.Application", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Platform_operator_links_Google_using_platform_cookie_without_assigning_organization_domain()
    {
        var domainText = $"operador-org-{Guid.NewGuid():N}.test";
        var identity = new FakeGoogleIdentity(Guid.NewGuid().ToString("N"), $"op-{Guid.NewGuid():N}@{domainText}");
        using var host = HostWith(identity);

        // Creamos una organización con el dominio verificado para confirmar que un operador nunca queda administrado (ADR 0042).
        using var ownerClient = Client(host);
        var owner = await AccountJourney.RegisterAsync(host, ownerClient, Ct);
        var tenant = Tenant.CreateBusiness("Org dominio operador", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        await using (var setupScope = host.Services.CreateAsyncScope())
        {
            var services = setupScope.ServiceProvider;
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            using (services.GetRequiredService<ITenantScope>().Enter(tenant.Id))
            {
                await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
                {
                    services.GetRequiredService<TenantSpaceProvisioner>().Stage(tenant,
                        TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"),
                        [owner.UserId], owner.UserId);
                    var domain = TenantDomain.Create(tenant.Id,
                        OrganizationEmailDomain.Create(domainText).Value, "token-op", nowUtc).Value;
                    domain.Verify(nowUtc);
                    services.GetRequiredService<ITenantDomainRepository>().Add(domain);
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, Ct);
            }
        }

        // Operador con cookie Identity.Platform (sin Identity.Application).
        using var setupOperator = Client(host);
        var op = await AccountJourney.RegisterAsync(host, setupOperator, Ct);
        await PlatformOperators.GrantAsync(host.Services, op.UserId, PlatformOperators.All, Ct);
        using var operatorClient = Client(host);
        await PlatformFactorJourney.SignInAsync(host.Services, operatorClient, op.Email.Value, op.UserId, Ct);

        using var csrf = await operatorClient.GetAsync("/api/auth/external/google/antiforgery", Ct);
        using var token = await csrf.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/me/external/google");
        request.Headers.Add("RequestVerificationToken", token!.RootElement.GetProperty("requestToken").GetString());
        using var challenged = await operatorClient.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Redirect, challenged.StatusCode);

        using var callback = await operatorClient.GetAsync("/api/auth/external/callback", Ct);
        Assert.Equal("/cuenta?google=linked", callback.Headers.Location?.ToString());

        await using var checkedScope = host.Services.CreateAsyncScope();
        var db = checkedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var method = await db.LoginMethods.AsNoTracking()
            .SingleAsync(row => row.UserId == op.UserId && row.Value == identity.Subject, Ct);
        Assert.Null(method.ManagedByTenantId);

        // Un correo del mismo dominio verificado que el operador suma desde Mi cuenta tampoco queda administrado.
        var email = $"op-correo-{Guid.NewGuid():N}@{domainText}";
        using var added = await AccountJourney.PostAsync(operatorClient, "/api/me/login-methods", new { email }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, added.StatusCode);
        using var addedJson = JsonDocument.Parse(await added.Content.ReadAsStringAsync(Ct));
        var methodId = addedJson.RootElement.GetProperty("methodId").GetGuid();
        var code = await PickupCodeReader.ReadAsync(host.Services, email, Ct);
        using var verified = await AccountJourney.PostAsync(operatorClient,
            $"/api/me/login-methods/{methodId:D}/verify", new { code }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        var emailMethod = await db.LoginMethods.AsNoTracking()
            .SingleAsync(row => row.UserId == op.UserId && row.Value == email, Ct);
        Assert.Null(emailMethod.ManagedByTenantId);
    }

    [Fact]
    public async Task Platform_operator_keeps_unmanaged_email_and_Google_when_organization_verifies_domain_later()
    {
        var domainText = $"operador-inverso-{Guid.NewGuid():N}.example";
        var identity = new FakeGoogleIdentity(Guid.NewGuid().ToString("N"),
            $"op-google-{Guid.NewGuid():N}@{domainText}");
        var dns = new FakeDnsTxtLookup();
        using var host = HostWith(identity, dns: dns);

        // 1) El operador ya tiene su correo y su Google en el dominio cuando nadie lo verificó todavía.
        using var setupOperator = Client(host);
        var op = await AccountJourney.RegisterAsync(host, setupOperator, Ct,
            Email.Create($"op-correo-{Guid.NewGuid():N}@{domainText}").Value);
        await PlatformOperators.GrantAsync(host.Services, op.UserId, PlatformOperators.All, Ct);
        using var operatorClient = Client(host);
        await PlatformFactorJourney.SignInAsync(host.Services, operatorClient, op.Email.Value, op.UserId, Ct);
        using var csrf = await operatorClient.GetAsync("/api/auth/external/google/antiforgery", Ct);
        using var token = await csrf.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        using var linkRequest = new HttpRequestMessage(HttpMethod.Post, "/api/me/external/google");
        linkRequest.Headers.Add("RequestVerificationToken", token!.RootElement.GetProperty("requestToken").GetString());
        using var challenged = await operatorClient.SendAsync(linkRequest, Ct);
        Assert.Equal(HttpStatusCode.Redirect, challenged.StatusCode);
        using var linkedCallback = await operatorClient.GetAsync("/api/auth/external/callback", Ct);
        Assert.Equal("/cuenta?google=linked", linkedCallback.Headers.Location?.ToString());

        // 2) Después, una organización cuya dueña usa un correo del mismo dominio lo verifica por TXT.
        using var ownerClient = Client(host);
        var owner = await AccountJourney.RegisterAsync(host, ownerClient, Ct,
            Email.Create($"duena-{Guid.NewGuid():N}@{domainText}").Value);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Org dominio posterior", Ct);
        await AccountJourney.AuthorizeAsync(ownerClient, "business", Ct, tenantId);
        using var registeredDomain = await AccountJourney.PostAsync(ownerClient, "/api/organization/settings/domains",
            new { domain = domainText }, Ct);
        Assert.Equal(HttpStatusCode.Created, registeredDomain.StatusCode);
        using var registeredDomainJson = JsonDocument.Parse(await registeredDomain.Content.ReadAsStringAsync(Ct));
        var domainId = registeredDomainJson.RootElement.GetProperty("id").GetGuid();
        dns.Set(domainText, registeredDomainJson.RootElement.GetProperty("txtRecordValue").GetString()!);
        using var verifiedDomain = await AccountJourney.PostAsync(ownerClient,
            $"/api/organization/settings/domains/{domainId:D}/verify", new { }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, verifiedDomain.StatusCode);

        // 3) La organización administra el correo de su dueña y ninguno del operador (ADR 0033 y ADR 0042).
        using var listedDomains = await ownerClient.GetAsync("/api/organization/settings/domains", Ct);
        Assert.Equal(HttpStatusCode.OK, listedDomains.StatusCode);
        using var listedDomainsJson = JsonDocument.Parse(await listedDomains.Content.ReadAsStringAsync(Ct));
        var domainItem = Assert.Single(listedDomainsJson.RootElement.EnumerateArray());
        Assert.Equal("Verified", domainItem.GetProperty("status").GetString());
        Assert.Equal(1, domainItem.GetProperty("managedEmailCount").GetInt32());
        await using (var checkedScope = host.Services.CreateAsyncScope())
        {
            var db = checkedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ownerMethod = await db.LoginMethods.AsNoTracking()
                .SingleAsync(row => row.UserId == owner.UserId && row.Value == owner.Email.Value, Ct);
            Assert.Equal(tenantId, ownerMethod.ManagedByTenantId);
            var emailMethod = await db.LoginMethods.AsNoTracking()
                .SingleAsync(row => row.UserId == op.UserId && row.Value == op.Email.Value, Ct);
            Assert.Null(emailMethod.ManagedByTenantId);
            var googleMethod = await db.LoginMethods.AsNoTracking()
                .SingleAsync(row => row.UserId == op.UserId && row.Value == identity.Subject, Ct);
            Assert.Null(googleMethod.ManagedByTenantId);
        }

        // 4) El operador sigue entrando a Plataforma por código y por Google.
        using var otpClient = Client(host);
        await PlatformFactorJourney.SignInAsync(host.Services, otpClient, op.Email.Value, op.UserId, Ct);
        using var otpMe = await otpClient.GetAsync("/api/me", Ct);
        Assert.Equal(HttpStatusCode.OK, otpMe.StatusCode);
        using var otpMeJson = await otpMe.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal("platform", otpMeJson!.RootElement.GetProperty("access").GetString());

        using var googleClient = Client(host);
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));
        var returnUrl = AuthorizePath("platform", challenge);
        using var googleChallenge = await googleClient.GetAsync(
            "/api/auth/external/google?returnUrl=" + Uri.EscapeDataString(returnUrl), Ct);
        Assert.Equal(HttpStatusCode.Redirect, googleChallenge.StatusCode);
        using var googleCallback = await googleClient.GetAsync("/api/auth/external/callback", Ct);
        Assert.Equal(HttpStatusCode.Redirect, googleCallback.StatusCode);
        Assert.Equal("/login?factor=pending", googleCallback.Headers.Location?.ToString());
        await PlatformFactorJourney.CompleteAsync(host.Services, googleClient, op.UserId, Ct);
        await AccountJourney.AuthorizeAsync(googleClient, "platform", Ct);
        using var googleMe = await googleClient.GetAsync("/api/me", Ct);
        Assert.Equal(HttpStatusCode.OK, googleMe.StatusCode);
        using var googleMeJson = await googleMe.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal("platform", googleMeJson!.RootElement.GetProperty("access").GetString());

        // 5) Si otro operador le quita el acceso, la cuenta pasa a ser como cualquier otra y la organización administra
        // su correo y su Google del dominio.
        using var managerClient = Client(host);
        var manager = await AccountJourney.RegisterAsync(host, managerClient, Ct);
        await PlatformOperators.GrantAsync(host.Services, manager.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(managerClient, "platform", Ct);
        using var detail = await managerClient.GetAsync($"/api/platform/accounts/{op.UserId:D}", Ct);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        using var detailJson = JsonDocument.Parse(await detail.Content.ReadAsStringAsync(Ct));
        using var removal = new HttpRequestMessage(HttpMethod.Delete, $"/api/platform/accounts/{op.UserId:D}/operator")
        {
            Content = JsonContent.Create(new
            {
                version = detailJson.RootElement.GetProperty("operatorVersion").GetUInt32(),
                reason = "Dejó el equipo",
            }),
        };
        removal.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var removed = await managerClient.SendAsync(removal, Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await using (var removedScope = host.Services.CreateAsyncScope())
        {
            var db = removedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var managedBy = await db.LoginMethods.AsNoTracking().Where(row => row.UserId == op.UserId)
                .Select(row => row.ManagedByTenantId).ToListAsync(Ct);
            Assert.Equal(2, managedBy.Count);
            Assert.All(managedBy, value => Assert.Equal(tenantId, value));
        }
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("invalid", false)]
    public async Task Account_link_callback_supports_missing_access_key_for_rolling_deploy_and_rejects_invalid(
        string? overrideAccess, bool expectedSuccess)
    {
        var identity = new FakeGoogleIdentity(Guid.NewGuid().ToString("N"),
            $"google-compat-{Guid.NewGuid():N}@example.test",
            MutateProperties: properties =>
            {
                if (overrideAccess is null) properties.Items.Remove(GoogleAccountLinkState.AccessKey);
                else properties.Items[GoogleAccountLinkState.AccessKey] = overrideAccess;
            });
        using var host = HostWith(identity);
        using var client = Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        using var csrf = await client.GetAsync("/api/auth/external/google/antiforgery", Ct);
        using var token = await csrf.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/me/external/google");
        request.Headers.Add("RequestVerificationToken", token!.RootElement.GetProperty("requestToken").GetString());
        using var challenged = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Redirect, challenged.StatusCode);

        using var callback = await client.GetAsync("/api/auth/external/callback", Ct);
        Assert.Equal(expectedSuccess ? "/cuenta?google=linked" : "/cuenta?error=Auth.ExternalLogin.Failed",
            callback.Headers.Location?.ToString());
        await using var checkedScope = host.Services.CreateAsyncScope();
        var db = checkedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(expectedSuccess, await db.LoginMethods.AnyAsync(
            row => row.UserId == account.UserId && row.Value == identity.Subject, Ct));
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> HostWith(FakeGoogleIdentity identity,
        TimeProvider? clock = null, IDnsTxtLookup? dns = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Authentication:Google:ClientId", string.Empty);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(identity);
                if (clock is not null)
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton(clock);
                }
                if (dns is not null)
                {
                    services.RemoveAll<IDnsTxtLookup>();
                    services.AddSingleton(dns);
                }
                services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, FakeGoogleHandler>(
                    GoogleDefaults.AuthenticationScheme, _ => { });
            });
        });

    private static HttpClient Client(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

    private static string AuthorizePath(string access, string challenge) =>
        "/connect/authorize?client_id=web&response_type=code" +
        "&redirect_uri=https%3A%2F%2Flocalhost%3A5174%2Fauth%2Fcallback" +
        "&scope=openid%20profile%20email%20api" +
        "&code_challenge=" + challenge + "&code_challenge_method=S256&access=" + access;

    private static async Task<HttpResponseMessage> StartGoogleSignupAsync(HttpClient client)
    {
        using var tokenResponse = await client.GetAsync(
            "/api/auth/external/google/antiforgery", Ct);
        Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);
        using var tokenBody = await tokenResponse.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        var requestToken = tokenBody!.RootElement.GetProperty("requestToken").GetString();
        Assert.False(string.IsNullOrEmpty(requestToken));

        return await client.PostAsync("/api/auth/external/google", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["signup"] = "true",
                ["acceptedTerms"] = "true",
                ["access"] = "consumer",
                ["returnTo"] = "/",
                ["culture"] = "es-AR",
                ["timeZoneId"] = "America/Argentina/Buenos_Aires",
                ["__RequestVerificationToken"] = requestToken,
            }), Ct);
    }

    private sealed record FakeGoogleIdentity(string Subject, string Email, bool? EmailVerified = true,
        Action<AuthenticationProperties>? MutateProperties = null);

    private sealed class FakeGoogleHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        FakeGoogleIdentity identity) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(AuthenticateResult.NoResult());

        protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
        {
            identity.MutateProperties?.Invoke(properties);
            List<Claim> claims =
            [
                new(ClaimTypes.NameIdentifier, identity.Subject),
                new(ClaimTypes.Email, identity.Email),
                new(ClaimTypes.Name, "Persona nueva"),
            ];
            if (identity.EmailVerified is { } verified)
                claims.Add(new Claim("email_verified", verified ? "true" : "false"));
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims,
                GoogleDefaults.AuthenticationScheme));
            await Context.SignInAsync(IdentityConstants.ExternalScheme, principal, properties);
            Response.Redirect(properties.RedirectUri ?? "/api/auth/external/callback");
        }
    }

    private sealed class FakeDnsTxtLookup : IDnsTxtLookup
    {
        private readonly Dictionary<string, IReadOnlyList<string>> records = new(StringComparer.Ordinal);
        public void Set(string domain, string value) => records[domain] = [value];
        public Task<Result<IReadOnlyList<string>>> FindTxtRecordsAsync(string domain, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(records.GetValueOrDefault(domain, [])));
    }
}
