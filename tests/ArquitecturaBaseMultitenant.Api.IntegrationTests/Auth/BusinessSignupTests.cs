using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Auth;

/// <summary>Valida el alta B2B real: la cookie de identidad crea organización y empresa sin abrir Personal.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class BusinessSignupTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Email_signup_creates_one_business_and_company_without_personal_and_replays_safely()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var email = $"business-signup-{Guid.NewGuid():N}@example.test";
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true,
        });

        using var requested = await PostAsync(client, "/api/auth/business-signup/code",
            new { email, acceptedTerms = true, culture = "es-AR", timeZoneId = "America/Argentina/Buenos_Aires" });
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await PickupCodeReader.ReadAsync(factory.Services, email, Ct);
        using var verified = await PostAsync(client, "/api/auth/business-signup/verify",
            new { email, code, acceptedTerms = true, culture = "es-AR", timeZoneId = "America/Argentina/Buenos_Aires" });
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        Assert.Contains(verified.Headers.GetValues("Set-Cookie"), value =>
            value.Contains("Identity.Application", StringComparison.Ordinal));

        using var antiforgery = await client.GetAsync("/api/auth/external/google/antiforgery", Ct);
        Assert.Equal(HttpStatusCode.OK, antiforgery.StatusCode);
        using var tokenBody = await antiforgery.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        var requestToken = tokenBody!.RootElement.GetProperty("requestToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(requestToken));

        var operationId = Guid.NewGuid();
        var content = JsonContent.Create(new
        {
            organizationName = "Organización E2E",
            slug = $"e2e-{Guid.NewGuid():N}"[..20],
            firstCompanyName = "Empresa E2E",
            taxId = (string?)null,
            acceptedTerms = true,
        });
        using var signup = new HttpRequestMessage(HttpMethod.Post, "/api/auth/business-signup") { Content = content };
        signup.Headers.Add("Idempotency-Key", operationId.ToString("D"));
        signup.Headers.Add("RequestVerificationToken", requestToken);
        using var created = await client.SendAsync(signup, Ct);
        Assert.True(created.StatusCode == HttpStatusCode.OK, await created.Content.ReadAsStringAsync(Ct));
        using var result = await created.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        var tenantId = result!.RootElement.GetProperty("tenantId").GetGuid();
        var slug = result.RootElement.GetProperty("slug").GetString()!;
        Assert.Equal("Active", result.RootElement.GetProperty("status").GetString());
        // «Espera aprobación» dice a qué correo avisamos, también si se entró con Google o con sesión.
        Assert.Equal(email, result.RootElement.GetProperty("notificationEmail").GetString());

        using var replayContent = JsonContent.Create(new
        {
            organizationName = "Organización E2E",
            slug,
            firstCompanyName = "Empresa E2E",
            taxId = (string?)null,
            acceptedTerms = true,
        });
        using var replay = new HttpRequestMessage(HttpMethod.Post, "/api/auth/business-signup")
        {
            Content = replayContent,
        };
        replay.Headers.Add("Idempotency-Key", operationId.ToString("D"));
        replay.Headers.Add("RequestVerificationToken", requestToken);
        using var replayed = await client.SendAsync(replay, Ct);
        Assert.Equal(HttpStatusCode.OK, replayed.StatusCode);
        Assert.Contains(replayed.Headers, header => header.Key == "Idempotent-Replayed");
        using var replayResult = await replayed.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(tenantId, replayResult!.RootElement.GetProperty("tenantId").GetGuid());
        Assert.Equal(email, replayResult.RootElement.GetProperty("notificationEmail").GetString());

        await AssertBusinessRowsAsync(email, tenantId, slug);
    }

    [Fact]
    public async Task Organization_creation_requires_an_identity_cookie_and_antiforgery()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
        });
        using var noSession = new HttpRequestMessage(HttpMethod.Post, "/api/auth/business-signup")
        {
            Content = JsonContent.Create(new
            {
                organizationName = "Organización",
                slug = "org-sin-sesion",
                firstCompanyName = "Empresa",
                acceptedTerms = true,
            }),
        };
        noSession.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));

        using var response = await client.SendAsync(noSession, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal("Validation.Failed", problem!.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_platform_operator_cannot_create_an_organization()
    {
        // ADR 0042: con la sesión de identidad o verificando el correo, un operador nunca queda como Dueño de una organización.
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true,
        });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, PlatformOperators.All, Ct);
        client.DefaultRequestHeaders.Authorization = null;

        using var antiforgery = await client.GetAsync("/api/auth/external/google/antiforgery", Ct);
        using var tokenBody = await antiforgery.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        using var signup = new HttpRequestMessage(HttpMethod.Post, "/api/auth/business-signup")
        {
            Content = JsonContent.Create(new
            {
                organizationName = "Organización del operador",
                slug = $"op-{Guid.NewGuid():N}"[..20],
                firstCompanyName = "Empresa del operador",
                taxId = (string?)null,
                acceptedTerms = true,
            }),
        };
        signup.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        signup.Headers.Add("RequestVerificationToken", tokenBody!.RootElement.GetProperty("requestToken").GetString());
        using var created = await client.SendAsync(signup, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, created.StatusCode);
        Assert.Equal("Tenancy.Access.PlatformOnly", (await created.Content.ReadFromJsonAsync<JsonDocument>(Ct))!
            .RootElement.GetProperty("code").GetString());

        await RecoveryJourney.AgeCodesAsync(factory, account.Email.Value, Ct);
        using var requested = await PostAsync(client, "/api/auth/business-signup/code",
            new { email = account.Email.Value, acceptedTerms = true, culture = "es-AR", timeZoneId = "America/Argentina/Buenos_Aires" });
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await PickupCodeReader.ReadAsync(factory.Services, account.Email.Value, Ct);
        using var verified = await PostAsync(client, "/api/auth/business-signup/verify",
            new { email = account.Email.Value, code, acceptedTerms = true, culture = "es-AR", timeZoneId = "America/Argentina/Buenos_Aires" });
        Assert.Equal(HttpStatusCode.Forbidden, verified.StatusCode);
        Assert.Equal("Tenancy.Access.PlatformOnly", (await verified.Content.ReadFromJsonAsync<JsonDocument>(Ct))!
            .RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_creation_that_reaches_the_service_checks_the_repetition_the_limit_and_the_slug()
    {
        // Sin la respuesta guardada por Idempotency-Key, el pedido llega al servicio: el mismo operationId con otros
        // datos es un conflicto, otra organización choca con el límite de organizaciones propias y otra cuenta no
        // puede usar el mismo slug.
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true,
        });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var operationId = Guid.NewGuid();
        var request = new BusinessSignupRequest("Organización repetida", $"rep-{Guid.NewGuid():N}"[..20],
            "Empresa repetida", null, true);

        var created = await CreateOrganizationAsync(account.UserId, operationId, request);
        var changed = await CreateOrganizationAsync(account.UserId, operationId,
            request with { FirstCompanyName = "Otra empresa" });
        var another = await CreateOrganizationAsync(account.UserId, Guid.NewGuid(),
            request with { Slug = $"otra-{Guid.NewGuid():N}"[..20] });
        using var otherClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true,
        });
        var otherAccount = await AccountJourney.RegisterAsync(factory, otherClient, Ct);
        var taken = await CreateOrganizationAsync(otherAccount.UserId, Guid.NewGuid(), request);

        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        Assert.Equal(operationId, created.Value.TenantId);
        Assert.Equal(TenantStatus.Active, created.Value.Status);
        Assert.False(created.Value.RequiresApproval);
        Assert.Equal(account.Email.Value, created.Value.NotificationEmail?.Value);
        Assert.Equal(TenantErrors.ProvisioningConflict.Code, changed.Error.Code);
        Assert.Equal(BusinessSignupErrors.LimitReachedCode, another.Error.Code);
        Assert.Equal(TenantSlugErrors.Taken.Code, taken.Error.Code);
    }

    [Fact]
    public async Task Concurrent_creations_with_one_slot_left_create_exactly_one_organization()
    {
        // KAN-675: la cuenta tiene un solo lugar libre (límite de organizaciones propias) y ocho pedidos distintos
        // llegan a la vez. El bloqueo de la cuenta serializa el conteo: uno crea y el resto choca con el límite.
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true,
        });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var requests = Enumerable.Range(0, 8).Select(index => new BusinessSignupRequest($"Organización {index}",
            $"conc-{Guid.NewGuid():N}"[..20], $"Empresa {index}", null, true)).ToArray();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = requests.Select(request => Task.Run(async () =>
        {
            await start.Task;
            return await CreateOrganizationAsync(account.UserId, Guid.NewGuid(), request);
        }, Ct)).ToArray();
        start.SetResult();
        var results = await Task.WhenAll(tasks);

        Assert.Single(results, result => result.IsSuccess);
        Assert.All(results.Where(result => result.IsFailure),
            result => Assert.Equal(BusinessSignupErrors.LimitReachedCode, result.Error.Code));
        Assert.Equal(requests.Length - 1, results.Count(result => result.IsFailure));
    }

    [Fact]
    public async Task Repeating_the_same_creation_without_the_saved_response_returns_the_organization()
    {
        // La respuesta guardada por Idempotency-Key venció o no llegó a guardarse: el mismo operationId con los
        // mismos datos llega al servicio y devuelve la organización que ya creó, sin crear otra.
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true,
        });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var operationId = Guid.NewGuid();
        var request = new BusinessSignupRequest("Organización idéntica", $"same-{Guid.NewGuid():N}"[..20],
            "Empresa idéntica", new BusinessSignupTaxId("AR-CUIT", "30-71234567-1"), true);

        var created = await CreateOrganizationAsync(account.UserId, operationId, request);
        var repeated = await CreateOrganizationAsync(account.UserId, operationId, request);

        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        Assert.True(repeated.IsSuccess, repeated.IsFailure ? repeated.Error.Code : null);
        Assert.Equal(created.Value, repeated.Value);
        Assert.Equal(operationId, repeated.Value.TenantId);
    }

    [Fact]
    public async Task Revoked_managed_email_is_withheld_and_rejected_by_business_signup_while_active_membership_still_works()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var domainText = $"acme-biz-{Guid.NewGuid():N}.example";
        var address = $"juan@{domainText}";
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        Guid userId = Guid.Empty;
        Guid ownerId = Guid.Empty;
        var tenant = Tenant.CreateBusiness("Acme Biz B1", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);

        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var services = seedScope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var users = services.GetRequiredService<IUserRepository>();
                var methods = services.GetRequiredService<ILoginMethodRepository>();
                ownerId = (await users.CreateAsync("Dueño Acme", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
                userId = (await users.CreateAsync("Juan Acme", "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
                var email = Email.Create(address).Value;
                var method = LoginMethod.CreateEmail(userId, email);
                method.Verify(nowUtc);
                method.MakePrimary();
                method.AssignManagedByOrganization(tenant.Id);
                methods.Add(method);
                await users.SetPrimaryEmailAsync(userId, email, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            using (services.GetRequiredService<ITenantScope>().Enter(tenant.Id))
            {
                await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
                {
                    services.GetRequiredService<TenantSpaceProvisioner>().Stage(tenant,
                        TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"),
                        [userId, ownerId], ownerId);
                    var domain = TenantDomain.Create(tenant.Id, OrganizationEmailDomain.Create(domainText).Value,
                        "token-biz-b1", nowUtc).Value;
                    domain.Verify(nowUtc);
                    services.GetRequiredService<ITenantDomainRepository>().Add(domain);
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, Ct);
            }
        }

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true,
        });

        // Emitimos un código mientras todavía está activo, y luego damos de baja la membresía antes de verificarlo.
        using var preRevokeRequest = await PostAsync(client, "/api/auth/business-signup/code",
            new { email = address, acceptedTerms = true, culture = "es-AR", timeZoneId = "America/Argentina/Buenos_Aires" });
        Assert.Equal(HttpStatusCode.Accepted, preRevokeRequest.StatusCode);
        var preRevokeCode = await PickupCodeReader.ReadAsync(factory.Services, address, Ct);

        await SetMemberActiveAsync(tenant.Id, userId, active: false);

        // 1) Verificar un código BusinessSignup existente con membresía dada de baja: falla con Invalid sin cookie.
        using var verifyRevoked = await PostAsync(client, "/api/auth/business-signup/verify",
            new { email = address, code = preRevokeCode, acceptedTerms = true, culture = "es-AR", timeZoneId = "America/Argentina/Buenos_Aires" });
        Assert.Equal(HttpStatusCode.BadRequest, verifyRevoked.StatusCode);
        Assert.False(verifyRevoked.Headers.Contains("Set-Cookie"));
        using (var problem = await verifyRevoked.Content.ReadFromJsonAsync<JsonDocument>(Ct))
            Assert.Equal(LoginCodeErrors.InvalidCode, problem!.RootElement.GetProperty("code").GetString());

        // 2) Pedir un nuevo código con membresía dada de baja: responde 202 pero NO envía correo (SentAtUtc null y sin nuevo Outbox).
        await RecoveryJourney.AgeCodesAsync(factory, address, Ct);
        var outboxBefore = await CountOutboxAsync(address);
        using var revokedRequest = await PostAsync(client, "/api/auth/business-signup/code",
            new { email = address, acceptedTerms = true, culture = "es-AR", timeZoneId = "America/Argentina/Buenos_Aires" });
        Assert.Equal(HttpStatusCode.Accepted, revokedRequest.StatusCode);
        Assert.Equal(outboxBefore, await CountOutboxAsync(address));
        Assert.Null(await LatestSentAtUtcAsync(address));

        // 3) Membresía reactivada: vuelve a mandar el código y verificar abre sesión normalmente.
        await SetMemberActiveAsync(tenant.Id, userId, active: true);
        await RecoveryJourney.AgeCodesAsync(factory, address, Ct);
        using var activeRequest = await PostAsync(client, "/api/auth/business-signup/code",
            new { email = address, acceptedTerms = true, culture = "es-AR", timeZoneId = "America/Argentina/Buenos_Aires" });
        Assert.Equal(HttpStatusCode.Accepted, activeRequest.StatusCode);
        var activeCode = await PickupCodeReader.ReadAsync(factory.Services, address, Ct);
        using var verifyActive = await PostAsync(client, "/api/auth/business-signup/verify",
            new { email = address, code = activeCode, acceptedTerms = true, culture = "es-AR", timeZoneId = "America/Argentina/Buenos_Aires" });
        Assert.Equal(HttpStatusCode.NoContent, verifyActive.StatusCode);
        Assert.Contains(verifyActive.Headers.GetValues("Set-Cookie"),
            value => value.Contains("Identity.Application", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Google_only_account_enters_business_signup_with_its_contact_email_until_its_managing_membership_ends(
        bool googleEnabled)
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        await using var host = ManagedGoogleAccount.Host(factory, googleEnabled);
        Assert.Equal(googleEnabled, host.Services.GetRequiredService<IGoogleAvailability>().IsEnabled);
        var account = await ManagedGoogleAccount.SeedAsync(factory.Services, "biz-google", Ct);
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false,
        });
        var request = new
        {
            email = account.Address,
            acceptedTerms = true,
            culture = "es-AR",
            timeZoneId = "America/Argentina/Buenos_Aires",
        };
        object Verify(string code) => new
        {
            email = account.Address,
            code,
            acceptedTerms = true,
            culture = "es-AR",
            timeZoneId = "America/Argentina/Buenos_Aires",
        };

        // Con la membresía activa, el código llega al correo de contacto y abre esa misma cuenta, sin crear otra.
        using (var requested = await PostAsync(client, "/api/auth/business-signup/code", request))
            Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await PickupCodeReader.ReadAsync(factory.Services, account.Address, Ct);
        using (var verified = await PostAsync(client, "/api/auth/business-signup/verify", Verify(code)))
        {
            Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
            Assert.Contains(verified.Headers.GetValues("Set-Cookie"),
                value => value.Contains("Identity.Application", StringComparison.Ordinal));
            Assert.Equal(account.UserId, SessionCookies.UserId(host.Services, verified));
        }
        Assert.Equal(0L, await CountLoginMethodsAsync(account.Address));

        // Un código pedido antes de la baja deja de servir, con el mismo rechazo que un código equivocado.
        await RecoveryJourney.AgeCodesAsync(factory, account.Address, Ct);
        using (var requested = await PostAsync(client, "/api/auth/business-signup/code", request))
            Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var earlier = await PickupCodeReader.ReadAsync(factory.Services, account.Address, Ct);
        await SetMemberActiveAsync(account.TenantId, account.UserId, active: false);
        using (var rejected = await PostAsync(client, "/api/auth/business-signup/verify", Verify(earlier)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.False(rejected.Headers.Contains("Set-Cookie"));
            using var problem = await rejected.Content.ReadFromJsonAsync<JsonDocument>(Ct);
            Assert.Equal(LoginCodeErrors.InvalidCode, problem!.RootElement.GetProperty("code").GetString());
        }

        // Después de la baja, el alta responde igual pero retiene el código: no lo manda al correo revocado.
        await RecoveryJourney.AgeCodesAsync(factory, account.Address, Ct);
        var outboxBefore = await CountOutboxAsync(account.Address);
        using (var withheld = await PostAsync(client, "/api/auth/business-signup/code", request))
            Assert.Equal(HttpStatusCode.Accepted, withheld.StatusCode);
        Assert.Equal(outboxBefore, await CountOutboxAsync(account.Address));
        Assert.Null(await LatestSentAtUtcAsync(account.Address));
        Assert.Equal(0L, await CountLoginMethodsAsync(account.Address));
    }

    [Fact]
    public async Task Business_signup_sends_no_code_when_two_accounts_share_a_verified_google_contact_email()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var account = await ManagedGoogleAccount.SeedAsync(factory.Services, "biz-twin", Ct);
        await ManagedGoogleAccount.AddTwinAsync(factory.Services, account.Address, Ct);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false,
        });

        // Un correo verificado es de una sola cuenta: con dos, el alta falla sin elegir ninguna y no emite el código.
        using var requested = await PostAsync(client, "/api/auth/business-signup/code", new
        {
            email = account.Address,
            acceptedTerms = true,
            culture = "es-AR",
            timeZoneId = "America/Argentina/Buenos_Aires",
        });
        Assert.Equal(HttpStatusCode.InternalServerError, requested.StatusCode);
        Assert.False(requested.Headers.Contains("Set-Cookie"));
        Assert.Null(await LatestSentAtUtcAsync(account.Address));
    }

    private async Task<long> CountLoginMethodsAsync(string value)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM identity.\"LoginMethods\" WHERE \"Value\" = @value";
        command.Parameters.AddWithValue("value", value);
        return (long)(await command.ExecuteScalarAsync(Ct) ?? 0L);
    }

    private async Task SetMemberActiveAsync(Guid tenantId, Guid userId, bool active)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var member = await services.GetRequiredService<IMemberRepository>().GetByUserIdAsync(userId, ct);
            Assert.NotNull(member);
            Assert.True((active ? member.Activate(nowUtc) : member.Deactivate()).IsSuccess);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private async Task<long> CountOutboxAsync(string address)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM platform.\"OutboxMessages\" WHERE \"OrderingKey\" = @email";
        command.Parameters.AddWithValue("email", address);
        return (long)(await command.ExecuteScalarAsync(Ct) ?? 0L);
    }

    private async Task<DateTime?> LatestSentAtUtcAsync(string address)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT "SentAtUtc" FROM identity."LoginCodes"
            WHERE "Destination" = @email
            ORDER BY "CreatedAtUtc" DESC LIMIT 1
            """;
        command.Parameters.AddWithValue("email", address);
        var result = await command.ExecuteScalarAsync(Ct);
        return result is DBNull or null ? null : (DateTime)result;
    }

    private async Task<Result<BusinessSignupResponse>> CreateOrganizationAsync(Guid userId, Guid operationId,
        BusinessSignupRequest request)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IBusinessSignupService>()
            .CreateOrganizationAsync(userId, operationId, request, Ct);
    }

    private async Task AssertBusinessRowsAsync(string email, Guid tenantId, string slug)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using (var tenantScope = connection.CreateCommand())
        {
            tenantScope.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false)";
            tenantScope.Parameters.AddWithValue("tenantId", tenantId.ToString("D"));
            await tenantScope.ExecuteScalarAsync(Ct);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT t."Kind", t."Status", t."Slug", c."Name", m."Status", access."RoleName",
                   (SELECT count(*) FROM platform."Tenants" personal
                    JOIN identity."UserTenantAccesses" pa ON pa."TenantId" = personal."Id"
                    WHERE pa."UserId" = u."Id" AND personal."Kind" = 'Personal')
            FROM identity."LoginMethods" lm
            JOIN identity."AspNetUsers" u ON u."Id" = lm."UserId"
            JOIN identity."UserTenantAccesses" access ON access."UserId" = u."Id"
            JOIN platform."Tenants" t ON t."Id" = access."TenantId"
            JOIN tenant."Members" m ON m."TenantId" = t."Id" AND m."UserId" = u."Id"
            JOIN tenant."Companies" c ON c."TenantId" = t."Id"
            WHERE lm."Value" = @email AND t."Id" = @tenantId
            """;
        command.Parameters.AddWithValue("email", email);
        command.Parameters.AddWithValue("tenantId", tenantId);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        Assert.Equal("Business", reader.GetString(0));
        Assert.Equal("Active", reader.GetString(1));
        Assert.Equal(slug, reader.GetString(2));
        Assert.Equal("Empresa E2E", reader.GetString(3));
        Assert.Equal("Active", reader.GetString(4));
        Assert.Equal("TenantAdmin", reader.GetString(5));
        Assert.Equal(0L, reader.GetInt64(6));
        Assert.False(await reader.ReadAsync(Ct));
        await reader.DisposeAsync();

        await using var membership = connection.CreateCommand();
        membership.CommandText = """
            SELECT count(*)
            FROM tenant."CompanyMemberships" cm
            JOIN tenant."RoleAssignments" assignment
              ON assignment."TenantId" = cm."TenantId"
             AND assignment."CompanyId" = cm."CompanyId"
             AND assignment."MemberId" = cm."MemberId"
            JOIN tenant."Roles" role
              ON role."TenantId" = assignment."TenantId"
             AND role."Id" = assignment."RoleId"
            WHERE cm."TenantId" = @tenantId
              AND cm."Status" = 'Active'
              AND role."Name" = 'CompanyAdmin'
            """;
        membership.Parameters.AddWithValue("tenantId", tenantId);
        Assert.Equal(1L, (long)(await membership.ExecuteScalarAsync(Ct))!);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, Ct);
    }
}
