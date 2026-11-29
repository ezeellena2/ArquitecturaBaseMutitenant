using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Auth;

/// <summary>
/// Comprueba ingreso y vinculación de Google con persistencia. Protege la pertenencia del identificador
/// externo y evita emitir sesión durante una baja pendiente.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class GoogleLoginTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("consumer")]
    [InlineData("business")]
    public async Task An_accepted_operator_cannot_create_a_public_session_through_Google(string access)
    {
        using var setup = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, setup, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, PlatformOperators.All, Ct);
        var subject = Guid.NewGuid().ToString("N");
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject, account.Email, true, null));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web&access=" + access, false, false), Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(AccessErrors.PlatformOnlyCode, result.Error.Code);
        Assert.Null(google.SignedInUserId);
        Assert.Equal(0, await CountMethodsAsync(subject));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Non_operator_entering_platform_with_Google_is_rejected_before_pending_deletion_and_linking(
        bool pendingDeletion)
    {
        using var setup = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, setup, Ct);
        if (pendingDeletion)
        {
            await using var deletionScope = factory.Services.CreateAsyncScope();
            var services = deletionScope.ServiceProvider;
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var requested = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
                ct => services.GetRequiredService<IUserRepository>().RequestDeletionAsync(account.UserId, "Prueba Google", nowUtc, 30, ct),
                CommitPolicy.OnSuccess, Ct);
            Assert.True(requested.IsSuccess);
        }
        var subject = Guid.NewGuid().ToString("N");
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject, account.Email, true, null));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web&access=platform", false, false), Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(AccessErrors.WrongCode, result.Error.Code);
        Assert.Null(google.SignedInUserId);
        Assert.Equal(0, await CountMethodsAsync(subject));
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.LoginAudits.AnyAsync(audit => audit.UserId == account.UserId
            && audit.Method == LoginAuditMethod.Google && audit.Succeeded, Ct));
        Assert.False(await db.AccountDeletionCancelTickets.AnyAsync(ticket => ticket.UserId == account.UserId, Ct));
    }

    [Fact]
    public async Task An_operator_entering_platform_with_Google_gets_the_pending_challenge_and_no_session()
    {
        var subject = Guid.NewGuid().ToString("N");
        var email = Email.Create("google-operator-" + subject + "@example.test").Value;
        var userId = Guid.Empty;
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var services = seedScope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var users = services.GetRequiredService<IUserRepository>();
                var user = await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct);
                userId = user.Id;
                var method = LoginMethod.CreateGoogle(user.Id, subject, email);
                method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                method.MakePrimary();
                services.GetRequiredService<ILoginMethodRepository>().Add(method);
                await users.SetPrimaryEmailAsync(user.Id, email, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        await PlatformOperators.GrantAsync(factory.Services, userId, PlatformOperators.All, Ct);
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject, email, true, null));
        var browser = new FactorBrowserDouble();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISignInService>();
            services.AddSingleton<ISignInService>(google);
            services.RemoveAll<IPlatformFactorBrowser>();
            services.AddSingleton<IPlatformFactorBrowser>(browser);
        }));
        await using var scope = host.Services.CreateAsyncScope();
        const string returnUrl = "/connect/authorize?client_id=web&access=platform";

        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest(returnUrl, false, false), Ct);

        // E9: Google probó el primer factor; sin sesión, sólo el desafío del navegador.
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.True(result.Value.PlatformFactorPending);
        Assert.Null(google.SignedInUserId);
        Assert.NotNull(browser.Written);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var challenge = await db.PlatformFactorChallenges.AsNoTracking().SingleAsync(item => item.Id == browser.Written!.ChallengeId, Ct);
        Assert.Equal(userId, challenge.UserId);
        Assert.Equal(PlatformFactorStep.Setup, challenge.Step);
        Assert.Equal(returnUrl, challenge.ReturnUrl);
        Assert.False(await db.PlatformSessions.AnyAsync(session => session.UserId == userId, Ct));
        Assert.False(await db.LoginAudits.AnyAsync(audit => audit.UserId == userId && audit.Succeeded, Ct));
    }

    [Fact]
    public async Task Pending_Google_proof_returns_cancel_ticket_without_signing_in()
    {
        var subject = Guid.NewGuid().ToString("N");
        var email = Email.Create("google-pending-" + subject + "@example.test").Value;
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var services = seedScope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var users = services.GetRequiredService<IUserRepository>();
                var user = await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct);
                var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
                var method = LoginMethod.CreateGoogle(user.Id, subject, email);
                method.Verify(nowUtc);
                method.MakePrimary();
                services.GetRequiredService<ILoginMethodRepository>().Add(method);
                await users.RequestDeletionAsync(user.Id, "Prueba Google", nowUtc, 30, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject, email, true, null));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web&access=business", false, false), Ct);

        Assert.Equal(AccountErrors.PendingDeletion.Code, result.Error.Code);
        Assert.NotNull(result.Error.Metadata);
        Assert.True(result.Error.Metadata.ContainsKey("cancelTicket"));
        Assert.Null(google.SignedInUserId);
    }

    [Fact]
    public async Task An_account_locked_by_failed_codes_still_enters_with_Google()
    {
        // B4: cualquiera que conozca el correo puede bloquear la cuenta fallando códigos; Google no mira ese bloqueo.
        var subject = Guid.NewGuid().ToString("N");
        var email = Email.Create("google-locked-" + subject + "@example.test").Value;
        var userId = Guid.Empty;
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var services = seedScope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var users = services.GetRequiredService<IUserRepository>();
                var user = await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct);
                userId = user.Id;
                var method = LoginMethod.CreateGoogle(user.Id, subject, email);
                method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                method.MakePrimary();
                services.GetRequiredService<ILoginMethodRepository>().Add(method);
                await users.SetPrimaryEmailAsync(user.Id, email, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject, email, true, null), lockedOut: true);
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web", false, false), Ct);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        Assert.Equal(userId, google.SignedInUserId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Explicit_link_does_not_take_a_Google_subject_or_email_from_another_account(bool googleConflict)
    {
        var subject = Guid.NewGuid().ToString("N");
        var email = Email.Create("google-conflict-" + subject + "@example.test").Value;
        var userId = Guid.Empty;
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var services = seedScope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var users = services.GetRequiredService<IUserRepository>();
                userId = (await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
                var other = await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct);
                var method = googleConflict ? LoginMethod.CreateGoogle(other.Id, subject, email)
                    : LoginMethod.CreateEmail(other.Id, email);
                method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                services.GetRequiredService<ILoginMethodRepository>().Add(method);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject, email, true, null));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IAccountGoogleService>()
            .LinkAsync(new LinkGoogleRequest(userId, userId), Ct);
        Assert.Equal(GoogleMethodErrors.AlreadyUsed.Code, result.Error.Code);
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ILoginMethodReader>().ListByUserIdAsync(userId, Ct));
        Assert.Null(google.SignedInUserId);
    }

    [Fact]
    public async Task Explicit_link_reclaims_another_accounts_pending_email_under_the_destination_lock()
    {
        var subject = Guid.NewGuid().ToString("N");
        var email = Email.Create("google-pending-link-" + subject + "@example.test").Value;
        var userId = Guid.Empty;
        var pendingOwnerId = Guid.Empty;
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var services = seedScope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var users = services.GetRequiredService<IUserRepository>();
                userId = (await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
                pendingOwnerId = (await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
                services.GetRequiredService<ILoginMethodRepository>()
                    .Add(LoginMethod.CreateEmail(pendingOwnerId, email));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject, email, true, null));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IAccountGoogleService>()
            .LinkAsync(new LinkGoogleRequest(userId, userId), Ct);

        Assert.True(result.IsSuccess);
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<ILoginMethodReader>()
            .ListByUserIdAsync(pendingOwnerId, Ct));
        var linked = Assert.Single(await scope.ServiceProvider.GetRequiredService<ILoginMethodReader>()
            .ListByUserIdAsync(userId, Ct));
        Assert.Equal(LoginMethodType.Google, linked.Type);
        Assert.Equal(subject, linked.Value);
        Assert.Equal(email, linked.ContactEmail);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Explicit_link_requires_the_same_account_session_and_verified_Google_email(
        bool sameSession, bool emailVerified)
    {
        var userId = Guid.Empty;
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var services = seedScope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                userId = (await services.GetRequiredService<IUserRepository>()
                    .CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        var subject = Guid.NewGuid().ToString("N");
        var email = Email.Create("google-explicit-" + subject + "@example.test").Value;
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject, email, emailVerified, null));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IAccountGoogleService>()
            .LinkAsync(new LinkGoogleRequest(userId, sameSession ? userId : Guid.CreateVersion7()), Ct);

        Assert.Equal(sameSession && emailVerified, result.IsSuccess);
        Assert.Null(google.SignedInUserId);
        Assert.Equal(sameSession && emailVerified ? 1 : 0, await CountMethodsAsync(subject));
        if (result.IsSuccess)
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var method = await context.LoginMethods.AsNoTracking().SingleAsync(row => row.UserId == userId, Ct);
            Assert.Equal(email, method.ContactEmail);
            Assert.True(method.IsPrimary);
            Assert.Equal(email.Value, (await context.Users.AsNoTracking().SingleAsync(row => row.Id == userId, Ct)).Email);
        }
    }

    [Fact]
    public async Task Login_door_does_not_create_an_account_for_an_unknown_Google_subject()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var subject = Guid.NewGuid().ToString("N");
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject,
            Email.Create($"google-{subject}@example.test").Value, true, "Persona nueva"));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web", false, false), Ct);

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.Google.AccountNotFound", result.Error.Code);
        Assert.Null(google.SignedInUserId);
        Assert.Equal(0, await CountMethodsAsync(subject));
    }

    [Fact]
    public async Task Registration_without_terms_is_rejected_before_creating_any_account()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var subject = Guid.NewGuid().ToString("N");
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject,
            Email.Create($"google-{subject}@example.test").Value, true, "Persona nueva"));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web", true, false), Ct);

        Assert.True(result.IsFailure);
        Assert.Equal("Validation.Failed", result.Error.Code);
        Assert.Contains("acceptedTerms", Assert.IsType<ValidationError>(result.Error).Errors.Keys);
        Assert.Equal(0, await CountMethodsAsync(subject));
    }

    [Fact]
    public async Task Unverified_Google_email_cannot_create_or_link_an_account()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var subject = Guid.NewGuid().ToString("N");
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject,
            Email.Create($"google-{subject}@example.test").Value, false, "Persona nueva"));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web", true, true), Ct);

        Assert.True(result.IsFailure);
        Assert.Equal("Auth.ExternalLogin.EmailNotVerified", result.Error.Code);
        Assert.Equal(0, await CountMethodsAsync(subject));
    }

    [Fact]
    public async Task Registration_creates_verified_Google_method_personal_space_and_both_legal_acceptances()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var subject = Guid.NewGuid().ToString("N");
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject,
            Email.Create($"google-{subject}@example.test").Value, true, "Persona nueva"));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web", true, true,
                "es-AR", "America/Argentina/Buenos_Aires"), Ct);

        Assert.True(result.IsSuccess);
        Assert.NotNull(google.SignedInUserId);
        Assert.Equal(1, await CountMethodsAsync(subject));
        Assert.Equal(2, await CountAcceptancesAsync(google.SignedInUserId.Value));
        Assert.Equal(1, await CountPersonalSpacesAsync(google.SignedInUserId.Value));
    }

    [Fact]
    public async Task Business_registration_creates_identity_without_a_personal_space()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var subject = Guid.NewGuid().ToString("N");
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject,
            Email.Create($"google-business-{subject}@example.test").Value, true, "Persona nueva"));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web&access=business", true,
                true, "es-AR", "America/Argentina/Buenos_Aires", Domain.Users.Access.Business), Ct);

        Assert.True(result.IsSuccess);
        Assert.NotNull(google.SignedInUserId);
        Assert.Equal(1, await CountMethodsAsync(subject));
        Assert.Equal(2, await CountAcceptancesAsync(google.SignedInUserId.Value));
        Assert.Equal(0, await CountPersonalSpacesAsync(google.SignedInUserId.Value));
    }

    [Fact]
    public async Task Verified_Google_email_links_an_existing_account_without_a_second_identity()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var address = $"google-link-{Guid.NewGuid():N}@example.test";
        var originalUserId = Guid.Empty;
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var services = seedScope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var users = services.GetRequiredService<IUserRepository>();
                var methods = services.GetRequiredService<ILoginMethodRepository>();
                var user = await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct);
                originalUserId = user.Id;
                var email = Email.Create(address).Value;
                var method = ArquitecturaBaseMultitenant.Domain.Authentication.LoginMethod.CreateEmail(user.Id, email);
                method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                method.MakePrimary();
                methods.Add(method);
                await users.SetPrimaryEmailAsync(user.Id, email, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        var subject = Guid.NewGuid().ToString("N");
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject,
            Email.Create(address).Value, true, "Nombre"));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web", false, false), Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, await CountMethodsAsync(subject));
        Assert.Equal(originalUserId, google.SignedInUserId);
        Assert.Equal(1, await CountUsersByEmailAsync(address));
    }

    [Fact]
    public async Task Verified_Google_email_neither_signs_in_nor_links_a_pending_operator_invitation()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var address = $"google-operador-{Guid.NewGuid():N}@example.test";
        var invitedId = Guid.Empty;
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var services = seedScope.ServiceProvider;
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var users = services.GetRequiredService<IUserRepository>();
                var user = await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct);
                invitedId = user.Id;
                var email = Email.Create(address).Value;
                var method = LoginMethod.CreateEmail(user.Id, email);
                method.Verify(nowUtc);
                method.MakePrimary();
                services.GetRequiredService<ILoginMethodRepository>().Add(method);
                await users.SetPrimaryEmailAsync(user.Id, email, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            // Como la deja «Invitar operador»: operadora, con la invitación sin aceptar (ADR 0042).
            Assert.Equal(1, await services.GetRequiredService<ApplicationDbContext>().Users
                .Where(user => user.Id == invitedId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.IsPlatformOperator, true)
                    .SetProperty(user => user.OperatorInvitationExpiresAtUtc, nowUtc.AddDays(7)), Ct));
        }
        var subject = Guid.NewGuid().ToString("N");
        var google = new GoogleSignInDouble(new ExternalLogin("Google", subject, Email.Create(address).Value, true, "Nombre"));
        await using var host = HostWith(google);
        await using var scope = host.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
            .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web&access=platform", false, false), Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(ExternalLoginErrors.FailedCode, result.Error.Code);
        Assert.Null(google.SignedInUserId);
        Assert.Equal(0, await CountMethodsAsync(subject));
    }

    [Fact]
    public async Task Revoked_managed_email_cannot_sign_in_or_link_Google_until_membership_is_active_while_linked_Google_keeps_working()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var domainText = $"acme-{Guid.NewGuid():N}.example";
        var address = $"juan@{domainText}";
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        Guid userId = Guid.Empty;
        Guid ownerId = Guid.Empty;
        var tenant = Tenant.CreateBusiness("Acme Google B1", requiresApproval: false);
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
                await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
                {
                    services.GetRequiredService<TenantSpaceProvisioner>().Stage(tenant,
                        TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"),
                        [userId, ownerId], ownerId);
                    var domain = TenantDomain.Create(tenant.Id, OrganizationEmailDomain.Create(domainText).Value,
                        "token-b1", nowUtc).Value;
                    domain.Verify(nowUtc);
                    services.GetRequiredService<ITenantDomainRepository>().Add(domain);
                    await Task.CompletedTask;
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct);
            }
            await SetMemberActiveAsync(tenant.Id, userId, active: false);
        }

        var subject = Guid.NewGuid().ToString("N");
        var login = new ExternalLogin("Google", subject, Email.Create(address).Value, true, "Juan");

        // 1) Membresía dada de baja, sin método Google previo: falla en ingreso y en alta sin sesión ni método.
        foreach (var isSignup in new[] { false, true })
        {
            var revokedDouble = new GoogleSignInDouble(login);
            await using var host = HostWith(revokedDouble);
            await using var scope = host.Services.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
                .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web&access=consumer",
                    isSignup, isSignup, "es-AR", "America/Argentina/Buenos_Aires", Access.Consumer), Ct);

            Assert.True(result.IsFailure);
            Assert.Equal(ExternalLoginErrors.FailedCode, result.Error.Code);
            Assert.Null(revokedDouble.SignedInUserId);
            Assert.Equal(0, await CountMethodsAsync(subject));
        }

        // 2) Membresía reactivada: ahora sí entra y vincula el método Google propio.
        await SetMemberActiveAsync(tenant.Id, userId, active: true);
        var activeDouble = new GoogleSignInDouble(login);
        await using (var host = HostWith(activeDouble))
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
                .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web&access=consumer", false, false), Ct);
            Assert.True(result.IsSuccess);
            Assert.Equal(userId, activeDouble.SignedInUserId);
            Assert.Equal(1, await CountMethodsAsync(subject));
        }

        // 3a) Membresía dada de baja otra vez: el Google corporativo ya vinculado (administrado) también queda rechazado.
        await SetMemberActiveAsync(tenant.Id, userId, active: false);
        var revokedLinkedDouble = new GoogleSignInDouble(login);
        await using (var host = HostWith(revokedLinkedDouble))
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
                .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web&access=consumer", false, false), Ct);
            Assert.True(result.IsFailure);
            Assert.Equal(ExternalLoginErrors.FailedCode, result.Error.Code);
            Assert.Null(revokedLinkedDouble.SignedInUserId);
        }

        // 3b) Un Google personal (otro dominio, sin organización administradora) sigue entrando con la membresía dada de baja.
        var personalSubject = Guid.NewGuid().ToString("N");
        var personalEmail = Email.Create("personal-" + personalSubject + "@example.test").Value;
        await using (var seedScope = factory.Services.CreateAsyncScope())
        {
            var services = seedScope.ServiceProvider;
            var verifiedAtUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                var personalGoogle = LoginMethod.CreateGoogle(userId, personalSubject, personalEmail);
                personalGoogle.Verify(verifiedAtUtc);
                services.GetRequiredService<ILoginMethodRepository>().Add(personalGoogle);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }
        var personalDouble = new GoogleSignInDouble(new ExternalLogin("Google", personalSubject, personalEmail, true, "Juan"));
        await using (var host = HostWith(personalDouble))
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<IExternalLoginService>()
                .SignInAsync(new ExternalSignInRequest("/connect/authorize?client_id=web&access=consumer", false, false), Ct);
            Assert.True(result.IsSuccess);
            Assert.Equal(userId, personalDouble.SignedInUserId);
        }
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

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> HostWith(GoogleSignInDouble google) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISignInService>();
            services.AddSingleton<ISignInService>(google);
        }));

    private async Task<long> CountMethodsAsync(string subject) => await ScalarAsync(
        "SELECT count(*) FROM identity.\"LoginMethods\" WHERE \"Type\" = 'Google' AND \"Value\" = @value", subject);

    private async Task<long> CountUsersByEmailAsync(string address) => await ScalarAsync(
        "SELECT count(*) FROM identity.\"LoginMethods\" WHERE \"Type\" = 'Email' AND \"Value\" = @value", address);

    private async Task<long> ScalarAsync(string sql, string value)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("value", value);
        return (long)(await command.ExecuteScalarAsync(Ct) ?? 0L);
    }

    private async Task<long> CountAcceptancesAsync(Guid userId) => await CountByUserAsync(
        "SELECT count(*) FROM identity.\"LegalAcceptances\" WHERE \"UserId\" = @userId", userId);

    private async Task<long> CountPersonalSpacesAsync(Guid userId) => await CountByUserAsync(
        "SELECT count(*) FROM identity.\"UserTenantAccesses\" a JOIN platform.\"Tenants\" t ON t.\"Id\" = a.\"TenantId\" WHERE a.\"UserId\" = @userId AND t.\"Kind\" = 'Personal'", userId);

    private async Task<long> CountByUserAsync(string sql, Guid userId)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("userId", userId);
        return (long)(await command.ExecuteScalarAsync(Ct) ?? 0L);
    }

    private sealed class FactorBrowserDouble : IPlatformFactorBrowser
    {
        public PlatformFactorBinding? Written { get; private set; }
        public PlatformFactorBinding? Read() => null;
        public void Write(PlatformFactorBinding binding) => Written = binding;
        public void Clear() => Written = null;
    }

    private sealed class GoogleSignInDouble(ExternalLogin login, bool lockedOut = false) : ISignInService
    {
        public Guid? SignedInUserId { get; private set; }

        public Task<ExternalLogin?> GetExternalLoginAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ExternalLogin?>(login);

        public Task SignOutExternalAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> IsLockedOutAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(lockedOut);

        public Task RegisterFailedAttemptAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ResetFailedAttemptsAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RevokeSessionsAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SignInAsync(Guid userId, Access access, CancellationToken cancellationToken)
        {
            SignedInUserId = userId;
            return Task.CompletedTask;
        }

        public Task SignInPlatformAsync(Guid userId, string sessionId, DateTime startedAtUtc,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string> GetSecurityStampAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult("google-double-stamp");

        public Task<DateTime?> GetLockoutEndUtcAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<DateTime?>(null);
    }
}
