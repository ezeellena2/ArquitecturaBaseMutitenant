using System.Net;
using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Auth;

/// <summary>
/// Comprueba el registro transaccional de cuenta, método, espacio personal y aceptación legal. Incluye
/// correos existentes y reservas pendientes para evitar crear o activar la cuenta equivocada.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class SignupTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Anonymous_signup_reclaims_a_pending_email_without_entering_its_previous_account()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var email = Email.Create("pending-signup-" + Guid.NewGuid().ToString("N") + "@example.test").Value;
        var userId = Guid.Empty;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                userId = (await services.GetRequiredService<IUserRepository>()
                    .CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
                services.GetRequiredService<ILoginMethodRepository>().Add(LoginMethod.CreateEmail(userId, email));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        using var client = factory.CreateClient();
        using var requested = await client.PostAsJsonAsync("/test/auth/signup", new { email = email.Value, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await ReadPickupCodeAsync(email.Value);
        using var verified = await client.PostAsJsonAsync("/test/auth/signup/verify",
            new { email = email.Value, code, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        Assert.True(verified.Headers.Contains("Set-Cookie"));
        await using var checkScope = factory.Services.CreateAsyncScope();
        var lookup = checkScope.ServiceProvider.GetRequiredService<IUserLookup>();
        var newOwner = await lookup.FindVerifiedUserIdAsync(LoginMethodType.Email, email.Value, Ct);
        Assert.NotNull(newOwner);
        Assert.NotEqual(userId, newOwner);
        Assert.Empty(await checkScope.ServiceProvider.GetRequiredService<ILoginMethodReader>().ListByUserIdAsync(userId, Ct));
    }

    [Fact]
    public async Task Pickup_signup_creates_one_identity_verified_method_personal_space_and_both_acceptances()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient();
        var address = $"signup-{Guid.NewGuid():N}@example.test";

        var requested = await client.PostAsJsonAsync("/test/auth/signup",
            new { email = address, acceptedTerms = true, culture = "en-US", timeZoneId = "America/New_York" }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);

        var code = await ReadPickupCodeAsync(address);
        var verified = await client.PostAsJsonAsync("/test/auth/signup/verify",
            new { email = address, code, acceptedTerms = true, culture = "en-US", timeZoneId = "America/New_York" }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        Assert.Contains(verified.Headers.GetValues("Set-Cookie"),
            value => value.Contains("Identity.Application", StringComparison.Ordinal));

        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using (var lookup = connection.CreateCommand())
        {
            lookup.CommandText = """
                SELECT a."TenantId"
                FROM identity."UserTenantAccesses" a
                JOIN identity."LoginMethods" lm ON lm."UserId" = a."UserId"
                WHERE lm."Value" = @email
                """;
            lookup.Parameters.AddWithValue("email", address);
            var tenantId = (Guid)(await lookup.ExecuteScalarAsync(Ct)
                ?? throw new Xunit.Sdk.XunitException("El índice no contiene el espacio personal."));
            await using var transaction = await connection.BeginTransactionAsync(Ct);
            await using var setTenant = connection.CreateCommand();
            setTenant.Transaction = transaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenant, true)";
            setTenant.Parameters.AddWithValue("tenant", tenantId.ToString());
            await setTenant.ExecuteNonQueryAsync(Ct);

            await AssertSignupRowsAsync(connection, transaction, address);
            await transaction.RollbackAsync(Ct);
        }
    }

    private static async Task AssertSignupRowsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, string address)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT count(DISTINCT u."Id"), count(DISTINCT lm."Id"),
                   count(DISTINCT t."Id"), count(DISTINCT m."Id"),
                   count(DISTINCT s."Id"), count(DISTINCT la."Id")
            FROM identity."AspNetUsers" u
            JOIN identity."LoginMethods" lm ON lm."UserId" = u."Id"
            JOIN tenant."Members" m ON m."UserId" = u."Id"
            JOIN platform."Tenants" t ON t."Id" = m."TenantId"
            JOIN tenant."TenantSettings" s ON s."TenantId" = t."Id"
            JOIN identity."LegalAcceptances" la ON la."UserId" = u."Id"
            WHERE lm."Value" = @email AND lm."VerifiedAtUtc" IS NOT NULL
              AND t."Kind" = 'Personal' AND m."Status" = 'Active'
              AND u."Culture" = 'en-US'
              AND u."TimeZoneId" = 'America/Argentina/Buenos_Aires'
              AND s."DefaultCurrency" = 'ARS'
            """;
        command.Parameters.AddWithValue("email", address);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        Assert.Equal(1, reader.GetInt64(0));
        Assert.Equal(1, reader.GetInt64(1));
        Assert.Equal(1, reader.GetInt64(2));
        Assert.Equal(1, reader.GetInt64(3));
        Assert.Equal(1, reader.GetInt64(4));
        Assert.Equal(2, reader.GetInt64(5));
    }

    [Fact]
    public async Task Existing_email_with_different_case_is_rejected_without_creating_second_account()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient();
        var address = $"existing-signup-{Guid.NewGuid():N}@example.test";
        var requested = await client.PostAsJsonAsync("/test/auth/signup",
            new { email = address, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await ReadPickupCodeAsync(address);
        var first = await client.PostAsJsonAsync("/test/auth/signup/verify",
            new { email = address, code, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);

        await using (var agingConnection = new NpgsqlConnection(factory.AdminConnectionString))
        {
            await agingConnection.OpenAsync(Ct);
            await using var age = agingConnection.CreateCommand();
            age.CommandText = """
                UPDATE identity."LoginCodes"
                SET "CreatedAtUtc" = "CreatedAtUtc" - interval '1 hour'
                WHERE "Destination" = @email
                """;
            age.Parameters.AddWithValue("email", address);
            await age.ExecuteNonQueryAsync(Ct);
        }

        var upperCaseAddress = address.ToUpperInvariant();
        var again = await client.PostAsJsonAsync("/test/auth/signup",
            new { email = upperCaseAddress, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        var problem = await again.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
        Assert.Equal("Auth.Signup.EmailTaken", problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("email", out _));
        Assert.False(again.Headers.Contains("Set-Cookie"));

        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT count(DISTINCT u."Id"), count(DISTINCT la."Id")
            FROM identity."AspNetUsers" u
            JOIN identity."LoginMethods" lm ON lm."UserId" = u."Id"
            JOIN identity."LegalAcceptances" la ON la."UserId" = u."Id"
            WHERE lm."Value" = @email
            """;
        command.Parameters.AddWithValue("email", address);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        Assert.Equal(1, reader.GetInt64(0));
        Assert.Equal(2, reader.GetInt64(1));
    }

    [Fact]
    public async Task Existing_email_business_signup_failures_lock_the_account_and_block_a_correct_code()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient();
        var address = $"signup-lockout-{Guid.NewGuid():N}@example.test";
        var userId = await CreateVerifiedEmailAccountAsync(address);

        for (var batch = 0; batch < 2; batch++)
        {
            if (batch > 0) await AgeLoginCodesAsync(address);
            var requested = await AccountJourney.PostAsync(client, "/api/auth/business-signup/code",
                new { email = address, acceptedTerms = true }, Ct);
            Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
            var correctCode = await ReadPickupCodeAsync(address);
            var wrongCode = correctCode == "000000" ? "999999" : "000000";
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var failed = await AccountJourney.PostAsync(client, "/api/auth/business-signup/verify",
                    new { email = address, code = wrongCode, acceptedTerms = true }, Ct);
                Assert.False(failed.Headers.Contains("Set-Cookie"));
                Assert.NotEqual(HttpStatusCode.NoContent, failed.StatusCode);
            }
        }

        await using (var scope = factory.Services.CreateAsyncScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<ISignInService>()
                .IsLockedOutAsync(userId, Ct));

        await AgeLoginCodesAsync(address);
        var finalRequest = await AccountJourney.PostAsync(client, "/api/auth/business-signup/code",
            new { email = address, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, finalRequest.StatusCode);
        var finalCode = await ReadPickupCodeAsync(address);
        var blocked = await AccountJourney.PostAsync(client, "/api/auth/business-signup/verify",
            new { email = address, code = finalCode, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        var problem = await blocked.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
        Assert.Equal("Identity.Account.LockedOut", problem.GetProperty("code").GetString());
        Assert.False(blocked.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Existing_email_locked_by_login_cannot_enter_through_business_signup()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient();
        var address = $"signup-bypass-{Guid.NewGuid():N}@example.test";
        var userId = await CreateVerifiedEmailAccountAsync(address);
        var requested = await AccountJourney.PostAsync(client, "/api/auth/business-signup/code",
            new { email = address, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await ReadPickupCodeAsync(address);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var signIn = services.GetRequiredService<ISignInService>();
                for (var attempt = 0; attempt < 10; attempt++)
                    await signIn.RegisterFailedAttemptAsync(userId, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        var blocked = await AccountJourney.PostAsync(client, "/api/auth/business-signup/verify",
            new { email = address, code, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.False(blocked.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Closed_signup_does_not_reveal_account_existence_without_a_valid_code()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient();
        var known = $"closed-known-{Guid.NewGuid():N}@example.test";
        var unknown = $"closed-unknown-{Guid.NewGuid():N}@example.test";
        await CreateVerifiedEmailAccountAsync(known);
        await SetConsumerSignupAsync("Closed");
        try
        {
            var knownResponse = await client.PostAsJsonAsync("/test/auth/signup/verify",
                new { email = known, code = "000000", acceptedTerms = true }, Ct);
            var unknownResponse = await client.PostAsJsonAsync("/test/auth/signup/verify",
                new { email = unknown, code = "000000", acceptedTerms = true }, Ct);

            Assert.Equal(HttpStatusCode.BadRequest, knownResponse.StatusCode);
            Assert.Equal(knownResponse.StatusCode, unknownResponse.StatusCode);
            var knownProblem = await knownResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
            var unknownProblem = await unknownResponse.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
            Assert.Equal(LoginCodeErrors.InvalidCode, knownProblem.GetProperty("code").GetString());
            Assert.Equal(knownProblem.GetProperty("code").GetString(), unknownProblem.GetProperty("code").GetString());
        }
        finally
        {
            await SetConsumerSignupAsync("Open");
        }
    }

    [Fact]
    public async Task Suspended_account_is_not_disclosed_by_invalid_signup_code()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        using var client = factory.CreateClient();
        var address = $"suspended-signup-{Guid.NewGuid():N}@example.test";
        var userId = await CreateVerifiedEmailAccountAsync(address);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var manager = services.GetRequiredService<UserManager<ApplicationUser>>();
                var user = await manager.FindByIdAsync(userId.ToString("D"));
                Assert.NotNull(user);
                Assert.True(user.Suspend().IsSuccess);
                Assert.True((await manager.UpdateAsync(user)).Succeeded);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        var response = await client.PostAsJsonAsync("/test/auth/signup/verify",
            new { email = address, code = "000000", acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
        Assert.Equal(LoginCodeErrors.InvalidCode, problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Closed_personal_signup_rejects_the_request_without_sending_a_code()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var address = $"closed-signup-{Guid.NewGuid():N}@example.test";
        await SetConsumerSignupAsync("Closed");
        try
        {
            using var client = factory.CreateClient();
            var response = await client.PostAsJsonAsync("/test/auth/signup",
                new { email = address, acceptedTerms = true }, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
            Assert.Equal("Auth.Signup.Closed", problem.GetProperty("code").GetString());

            await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM identity.\"LoginCodes\" WHERE \"Destination\" = @email";
            command.Parameters.AddWithValue("email", address);
            Assert.Equal(0L, await command.ExecuteScalarAsync(Ct));
        }
        finally
        {
            await SetConsumerSignupAsync("Open");
        }
    }

    [Fact]
    public async Task Revoked_managed_email_cannot_enter_through_personal_signup_code_or_verification()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var domainText = $"acme-pers-{Guid.NewGuid():N}.example";
        var address = $"juan@{domainText}";
        var email = Email.Create(address).Value;
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        Guid userId = Guid.Empty;
        Guid ownerId = Guid.Empty;
        var tenant = Tenant.CreateBusiness("Acme Pers B1", requiresApproval: false);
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
                        "token-pers-b1", nowUtc).Value;
                    domain.Verify(nowUtc);
                    services.GetRequiredService<ITenantDomainRepository>().Add(domain);
                    return Task.FromResult(Result.Success());
                }, CommitPolicy.OnSuccess, Ct);
            }
        }

        await SetMemberActiveAsync(tenant.Id, userId, active: false);
        using var client = factory.CreateClient();

        // 1) Pedir código de alta personal con correo administrado revocado: no manda código ni abre sesión.
        using var requested = await client.PostAsJsonAsync("/test/auth/signup",
            new { email = address, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, requested.StatusCode);
        Assert.False(requested.Headers.Contains("Set-Cookie"));

        // 2) Incluso si existiera un código Signup vigente en carrera, verificar con membresía dada de baja rechaza sin cookie.
        const string code = "654321";
        await SeedSignupCodeAsync(email, code);
        using var verifyRevoked = await client.PostAsJsonAsync("/test/auth/signup/verify",
            new { email = address, code, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, verifyRevoked.StatusCode);
        Assert.False(verifyRevoked.Headers.Contains("Set-Cookie"));
        var problem = await verifyRevoked.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
        Assert.Equal(LoginCodeErrors.InvalidCode, problem.GetProperty("code").GetString());

        // 3) Con la membresía activa nuevamente, verificar un código Signup vigente vuelve a entrar.
        await SetMemberActiveAsync(tenant.Id, userId, active: true);
        await SeedSignupCodeAsync(email, code);
        using var verifyActive = await client.PostAsJsonAsync("/test/auth/signup/verify",
            new { email = address, code, acceptedTerms = true }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, verifyActive.StatusCode);
        Assert.Contains(verifyActive.Headers.GetValues("Set-Cookie"),
            value => value.Contains("Identity.Application", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Google_only_contact_email_is_taken_and_a_racing_signup_code_enters_that_account_only_while_its_membership_is_active(
        bool googleEnabled)
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        await using var host = ManagedGoogleAccount.Host(factory, googleEnabled);
        Assert.Equal(googleEnabled, host.Services.GetRequiredService<IGoogleAvailability>().IsEnabled);
        var account = await ManagedGoogleAccount.SeedAsync(factory.Services, "pers-google", Ct);
        var email = Email.Create(account.Address).Value;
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
        const string code = "654321";
        var verify = new
        {
            email = account.Address,
            code,
            acceptedTerms = true,
            culture = "es-AR",
            timeZoneId = "America/Argentina/Buenos_Aires",
        };

        // El correo de contacto de un Google ya es de una cuenta: el alta personal no manda código.
        await AssertEmailTakenAsync(client, request);

        // Un código vigente de antes de que ese Google tomara el correo (una carrera) entra a esa cuenta, sin crear otra.
        await SeedSignupCodeAsync(email, code, host.Services);
        using (var verified = await AccountJourney.PostAsync(client, "/api/auth/signup/verify", verify, Ct))
        {
            Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
            Assert.Contains(verified.Headers.GetValues("Set-Cookie"),
                value => value.Contains("Identity.Application", StringComparison.Ordinal));
            Assert.Equal(account.UserId, SessionCookies.UserId(host.Services, verified));
        }
        Assert.Equal(0L, await CountLoginMethodsAsync(account.Address));

        // Terminada la membresía, sigue sin mandar código y el de la carrera da el rechazo de un código equivocado.
        await SetMemberActiveAsync(account.TenantId, account.UserId, active: false);
        await AssertEmailTakenAsync(client, request);
        await SeedSignupCodeAsync(email, code, host.Services);
        using (var rejected = await AccountJourney.PostAsync(client, "/api/auth/signup/verify", verify, Ct))
        {
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.False(rejected.Headers.Contains("Set-Cookie"));
            var problem = await rejected.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
            Assert.Equal(LoginCodeErrors.InvalidCode, problem.GetProperty("code").GetString());
        }
        Assert.Equal(0L, await CountLoginMethodsAsync(account.Address));
    }

    private static async Task AssertEmailTakenAsync<T>(HttpClient client, T request)
    {
        using var response = await AccountJourney.PostAsync(client, "/api/auth/signup", request, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct);
        Assert.Equal(SignupErrors.EmailTakenCode, problem.GetProperty("code").GetString());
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

    // Cada host sortea su clave de los códigos: se siembra con la del host que recibe el pedido.
    private async Task SeedSignupCodeAsync(Email email, string code, IServiceProvider? host = null)
    {
        await using var scope = (host ?? factory.Services).CreateAsyncScope();
        var services = scope.ServiceProvider;
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var destination = LoginCodeDestination.ForEmail(email);
        var hash = services.GetRequiredService<ILoginCodeHasher>().Hash(destination, LoginCodePurpose.Signup, code);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
        {
            services.GetRequiredService<ILoginCodeRepository>().Add(
                LoginCode.Issue(destination, LoginCodePurpose.Signup, requestedByUserId: null, hash, nowUtc,
                    TimeSpan.FromMinutes(10), maxAttempts: 5));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private async Task<Guid> CreateVerifiedEmailAccountAsync(string address)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var email = Email.Create(address).Value;
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        Guid userId = Guid.Empty;

        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var users = services.GetRequiredService<IUserRepository>();
            userId = (await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            var method = LoginMethod.CreateEmail(userId, email);
            method.Verify(nowUtc);
            method.MakePrimary();
            services.GetRequiredService<ILoginMethodRepository>().Add(method);
            await users.SetPrimaryEmailAsync(userId, email, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        return userId;
    }

    private async Task AgeLoginCodesAsync(string address)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE identity."LoginCodes"
            SET "CreatedAtUtc" = "CreatedAtUtc" - interval '1 hour'
            WHERE "Destination" = @email
            """;
        command.Parameters.AddWithValue("email", address);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task SetConsumerSignupAsync(string mode)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE platform."PlatformSettings" SET "ConsumerSignup" = @mode
            WHERE "Id" = '00000000-0000-0000-0000-000000000001'
            """;
        command.Parameters.AddWithValue("mode", mode);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Ct));
        await factory.Services.GetRequiredService<HybridCache>().RemoveAsync("p:settings", Ct);
    }

    private Task<string> ReadPickupCodeAsync(string email) =>
        PickupCodeReader.ReadAsync(factory.Services, email, Ct);
}
