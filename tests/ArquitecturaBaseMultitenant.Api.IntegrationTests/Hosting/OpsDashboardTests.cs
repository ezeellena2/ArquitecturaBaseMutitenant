using System.Net;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Hangfire;
using Hangfire.Common;
using Hangfire.Storage;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// ADR 0076 §7 (B4, KAN-437): comprueba el tablero de solo lectura en <c>/ops/hangfire</c> (host exacto del origen
/// público, sesión vigente de Plataforma con segundo factor, lectura en vivo de <c>platform.audit.read</c>, validación
/// de <c>Origin</c> y antifalsificación en <c>POST</c>, bloqueo de «Trigger» y «Delete», ausencia de cadenas de
/// conexión y conservación de la CSP).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class OpsDashboardTests(ApiFactory factory) : IDisposable
{
    private readonly WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder =>
        builder.UseSetting("Authentication:LoginCode:ResendCooldownSeconds", "0"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => host.Dispose();

    [Fact]
    public async Task Operator_with_audit_read_views_dashboard_without_connection_string_or_relaxed_csp()
    {
        await host.Services.GetRequiredService<ScheduledJobCatalogSync>().SyncAsync(Ct);
        var operatorAccount = await CreateOperatorAsync([PlatformPermissions.Audit.Read]);
        using var browser = CreateClient("localhost");
        await PlatformLoginAsync(browser, operatorAccount);

        using var baselineResponse = await browser.GetAsync("/api/no-existe", Ct);
        var baselineCsp = Assert.Single(baselineResponse.Headers.GetValues("Content-Security-Policy"));

        foreach (var path in new[] { "/ops/hangfire", "/ops/hangfire/servers", "/ops/hangfire/recurring" })
        {
            using var response = await browser.GetAsync(path, Ct);
            var html = await response.Content.ReadAsStringAsync(Ct);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains("href=\"/plataforma\"", html, StringComparison.Ordinal);
            Assert.DoesNotContain("mt_app", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("mt_owner", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Password=", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(factory.DatabaseName, html, StringComparison.OrdinalIgnoreCase);

            if (path == "/ops/hangfire/recurring")
            {
                var safetyNet = Assert.Single(html.Split("</tr>", StringSplitOptions.RemoveEmptyEntries),
                    row => row.Contains("platform.background-safety-net", StringComparison.Ordinal));
                Assert.Contains("*/15 * * * *", WebUtility.HtmlDecode(safetyNet), StringComparison.Ordinal);
            }

            var csp = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
            Assert.Equal(baselineCsp, csp);
            var scriptSrc = Assert.Single(
                csp.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                directive => directive.StartsWith("script-src ", StringComparison.Ordinal));
            Assert.DoesNotContain("'unsafe-inline'", scriptSrc, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("'unsafe-eval'", scriptSrc, StringComparison.OrdinalIgnoreCase);
        }

        // Una subruta inexistente bajo /ops sigue respondiendo 404 ProblemDetails también en el host principal.
        using var unknown = await browser.GetAsync("/ops/no-existe", Ct);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("application/problem+json", unknown.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Operator_without_audit_read_receives_404_immediately_even_after_live_revocation()
    {
        var withoutAudit = await CreateOperatorAsync([PlatformPermissions.Tenants.Read]);
        using (var restrictedBrowser = CreateClient("localhost"))
        {
            await PlatformLoginAsync(restrictedBrowser, withoutAudit);
            using var denied = await restrictedBrowser.GetAsync("/ops/hangfire", Ct);
            Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        }

        var operatorAccount = await CreateOperatorAsync([PlatformPermissions.Audit.Read, PlatformPermissions.Tenants.Read]);
        using var browser = CreateClient("localhost");
        await PlatformLoginAsync(browser, operatorAccount);

        using (var allowed = await browser.GetAsync("/ops/hangfire", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        // Se quita platform.audit.read mientras la sesión de Plataforma sigue abierta en el navegador.
        await PlatformOperators.GrantAsync(host.Services, operatorAccount.UserId, [PlatformPermissions.Tenants.Read], Ct);

        using var afterRevocation = await browser.GetAsync("/ops/hangfire", Ct);
        Assert.Equal(HttpStatusCode.NotFound, afterRevocation.StatusCode);
    }

    [Fact]
    public async Task Anonymous_business_account_or_revoked_platform_session_redirects_to_plataforma()
    {
        using (var anonymous = CreateClient("localhost"))
        {
            using var redirected = await anonymous.GetAsync("/ops/hangfire", Ct);
            Assert.Equal(HttpStatusCode.Redirect, redirected.StatusCode);
            Assert.Equal("/plataforma", redirected.Headers.Location?.OriginalString);
        }

        using (var businessBrowser = CreateClient("localhost"))
        {
            var businessPerson = await AccountJourney.RegisterAsync(host, businessBrowser, Ct);
            await OrganizationJourney.StageAsync(factory, businessPerson, "TableroEmpresa " + Guid.NewGuid().ToString("N"), Ct);

            using var redirected = await businessBrowser.GetAsync("/ops/hangfire", Ct);
            Assert.Equal(HttpStatusCode.Redirect, redirected.StatusCode);
            Assert.Equal("/plataforma", redirected.Headers.Location?.OriginalString);
        }

        var operatorAccount = await CreateOperatorAsync(PlatformOperators.All);
        using var operatorBrowser = CreateClient("localhost");
        await PlatformLoginAsync(operatorBrowser, operatorAccount);

        using (var active = await operatorBrowser.GetAsync("/ops/hangfire", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, active.StatusCode);
        }

        await RevokeSessionsAsync(operatorAccount.UserId);

        using var afterSessionClosed = await operatorBrowser.GetAsync("/ops/hangfire", Ct);
        Assert.Equal(HttpStatusCode.Redirect, afterSessionClosed.StatusCode);
        Assert.Equal("/plataforma", afterSessionClosed.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("empresa.localhost")]
    [InlineData("empresa.localtest.me")]
    [InlineData("api-internal.azurecontainerapps.io")]
    public async Task Organization_subdomain_or_non_public_host_returns_404_even_with_operator_cookie(string requestHost)
    {
        var operatorAccount = await CreateOperatorAsync(PlatformOperators.All);
        using var mainBrowser = CreateClient("localhost");
        var platformCookie = await PlatformLoginCookieAsync(mainBrowser, operatorAccount);

        using var otherHostClient = CreateClient(requestHost);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/ops/hangfire");
        request.Headers.Add("Cookie", platformCookie);

        using var response = await otherHostClient.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Post_requires_exact_public_origin_and_antiforgery_token()
    {
        var operatorAccount = await CreateOperatorAsync(PlatformOperators.All);
        using var browser = CreateClient("localhost");
        await PlatformLoginAsync(browser, operatorAccount);

        var (csrfHeader, csrfToken) = await ReadCsrfAsync(browser);
        var publicOrigin = PublicOriginAuthority();

        // 1. Sin Origin → 404.
        using (var withoutOrigin = new HttpRequestMessage(HttpMethod.Post, "/ops/hangfire/stats")
        {
            Content = new FormUrlEncodedContent([]),
        })
        {
            withoutOrigin.Headers.Add(csrfHeader, csrfToken);
            using var response = await browser.SendAsync(withoutOrigin, Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        // 2. Con Origin de otro sitio o subdominio → 404.
        foreach (var hostileOrigin in new[] { "https://evil.example", "https://empresa.localhost:5174" })
        {
            using var wrongOrigin = new HttpRequestMessage(HttpMethod.Post, "/ops/hangfire/stats")
            {
                Content = new FormUrlEncodedContent([]),
            };
            wrongOrigin.Headers.Add("Origin", hostileOrigin);
            wrongOrigin.Headers.Add(csrfHeader, csrfToken);
            using var response = await browser.SendAsync(wrongOrigin, Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        // 3. Con Origin válido pero sin token antifalsificación → rechazado por antiforgery.
        using (var withoutCsrf = new HttpRequestMessage(HttpMethod.Post, "/ops/hangfire/stats")
        {
            Content = new FormUrlEncodedContent([]),
        })
        {
            withoutCsrf.Headers.Add("Origin", publicOrigin);
            using var response = await browser.SendAsync(withoutCsrf, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        // 4. Con Origin válido y token antifalsificación del tablero → 200 JSON (lectura de métricas en vivo).
        using (var validStats = new HttpRequestMessage(HttpMethod.Post, "/ops/hangfire/stats")
        {
            Content = new FormUrlEncodedContent([]),
        })
        {
            validStats.Headers.Add("Origin", publicOrigin);
            validStats.Headers.Add(csrfHeader, csrfToken);
            using var response = await browser.SendAsync(validStats, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task Read_only_dashboard_blocks_trigger_and_delete_commands()
    {
        const string jobId = "ops.readonly-probe";
        var storage = host.Services.GetRequiredService<JobStorage>();
        var manager = host.Services.GetRequiredService<IRecurringJobManager>();

        manager.AddOrUpdate(
            jobId,
            Job.FromExpression<ScheduledJobDispatcher>(dispatcher => dispatcher.RunAsync(jobId, CancellationToken.None)),
            "0 4 * * *",
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

        try
        {
            var enqueuedBefore = storage.GetMonitoringApi().EnqueuedCount("default");

            var operatorAccount = await CreateOperatorAsync(PlatformOperators.All);
            using var browser = CreateClient("localhost");
            await PlatformLoginAsync(browser, operatorAccount);

            var (csrfHeader, csrfToken) = await ReadCsrfAsync(browser);
            var publicOrigin = PublicOriginAuthority();

            foreach (var action in new[] { "/ops/hangfire/recurring/trigger", "/ops/hangfire/recurring/remove" })
            {
                using var command = new HttpRequestMessage(HttpMethod.Post, action)
                {
                    Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("jobs[]", jobId)]),
                };
                command.Headers.Add("Origin", publicOrigin);
                command.Headers.Add(csrfHeader, csrfToken);

                using var response = await browser.SendAsync(command, Ct);
                Assert.False(response.IsSuccessStatusCode);
            }

            using var connection = storage.GetConnection();
            Assert.Contains(connection.GetRecurringJobs(), job => job.Id == jobId);
            Assert.Equal(enqueuedBefore, storage.GetMonitoringApi().EnqueuedCount("default"));
        }
        finally
        {
            manager.RemoveIfExists(jobId);
        }
    }

    private HttpClient CreateClient(string requestHost) => host.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri($"https://{requestHost}"),
        AllowAutoRedirect = false,
    });

    private string PublicOriginAuthority() =>
        host.Services.GetRequiredService<IPublicOrigin>().Value!.GetLeftPart(UriPartial.Authority);

    private async Task<AccountJourney> CreateOperatorAsync(IReadOnlyCollection<string> permissions)
    {
        using var setup = CreateClient("localhost");
        var account = await AccountJourney.RegisterAsync(host, setup, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, permissions, Ct);
        return account;
    }

    private async Task PlatformLoginAsync(HttpClient browser, AccountJourney account)
    {
        _ = await PlatformLoginCookieAsync(browser, account);
    }

    private async Task<string> PlatformLoginCookieAsync(HttpClient browser, AccountJourney account)
    {
        using (var requested = await AccountJourney.PostAsync(browser, "/api/auth/login-code", new { email = account.Email.Value }, Ct))
        {
            Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        }

        var code = await PickupCodeReader.ReadAsync(host.Services, account.Email.Value, Ct);
        using (var verified = await AccountJourney.PostAsync(
            browser,
            "/api/auth/login-code/verify",
            new { email = account.Email.Value, code, returnUrl = "/connect/authorize?access=platform" },
            Ct))
        {
            Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        }

        using var challenge = await browser.GetAsync(PlatformFactorJourney.Path, Ct);
        Assert.Equal(HttpStatusCode.OK, challenge.StatusCode);
        using var challengeDoc = System.Text.Json.JsonDocument.Parse(await challenge.Content.ReadAsStringAsync(Ct));
        var secret = challengeDoc.RootElement.GetProperty("secret").GetString()!;

        using (var factorVerified = await PlatformFactorJourney.PostAsync(
            host.Services,
            browser,
            PlatformFactorJourney.Path + "/verify",
            new { method = "authenticator", code = PlatformFactorJourney.Code(secret, host.Services) },
            Ct))
        {
            Assert.Equal(HttpStatusCode.OK, factorVerified.StatusCode);
        }

        using var completed = await PlatformFactorJourney.PostAsync(
            host.Services,
            browser,
            PlatformFactorJourney.Path + "/complete",
            new { savedRecoveryCodes = true },
            Ct);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        var setCookie = Assert.Single(
            completed.Headers.GetValues("Set-Cookie"),
            header => header.StartsWith(".AspNetCore.Identity.Platform=", StringComparison.Ordinal));
        return setCookie[..setCookie.IndexOf(';', StringComparison.Ordinal)];
    }

    private static async Task<(string Header, string Token)> ReadCsrfAsync(HttpClient browser)
    {
        using var page = await browser.GetAsync("/ops/hangfire", Ct);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync(Ct);

        var header = CsrfHeaderRegex().Match(html).Groups[1].Value;
        var token = CsrfTokenRegex().Match(html).Groups[1].Value;
        Assert.False(string.IsNullOrEmpty(header));
        Assert.False(string.IsNullOrEmpty(token));
        return (header, token);
    }

    private async Task RevokeSessionsAsync(Guid userId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await services.GetRequiredService<ISignInService>().RevokeSessionsAsync(userId, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    [GeneratedRegex("""<meta\s+name="csrf-header"\s+content="([^"]+)"\s*/?>""", RegexOptions.CultureInvariant)]
    private static partial Regex CsrfHeaderRegex();

    [GeneratedRegex("""<meta\s+name="csrf-token"\s+content="([^"]+)"\s*/?>""", RegexOptions.CultureInvariant)]
    private static partial Regex CsrfTokenRegex();
}
