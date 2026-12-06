using System.Security.Claims;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.Contracts.Auth;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Application.Services.Invitations;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>Reglas de aceptación con Identity, UoW, outbox y PostgreSQL reales; HTTP/idempotencia se prueban en T08.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class InvitationAcceptanceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Http_accept_replays_after_a_lost_response_and_restores_business_access_only_for_the_original_browser()
    {
        var issued = await IssueAsync("none");
        using var client = factory.CreateClient(new()
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false,
        });

        using var csrfResponse = await client.GetAsync("/api/auth/external/google/antiforgery", Ct);
        csrfResponse.EnsureSuccessStatusCode();
        var csrf = await csrfResponse.Content.ReadFromJsonAsync<GoogleSignupAntiforgeryHttpResponse>(Ct);
        var csrfCookie = CookiePair(csrfResponse, "__Host-MtSignupCsrf");

        using var missingCsrf = await client.PostAsJsonAsync("/api/invitations/preview", new { issued.Token }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);

        using var previewRequest = JsonRequest(HttpMethod.Post, "/api/invitations/preview", new { issued.Token }, csrfCookie);
        previewRequest.Headers.Add("RequestVerificationToken", csrf!.RequestToken);
        using var preview = await client.SendAsync(previewRequest, Ct);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var previewJson = JsonDocument.Parse(await preview.Content.ReadAsStringAsync(Ct));
        Assert.Equal("NoAccount", previewJson.RootElement.GetProperty("state").GetString());
        Assert.Equal("/api/invitations/preview", preview.RequestMessage!.RequestUri!.AbsolutePath);
        Assert.Null(preview.Headers.Location);
        var continuationCookie = CookiePair(preview, "__Host-MtInvitation");
        var rawContinuation = continuationCookie[(continuationCookie.IndexOf('=') + 1)..];
        Assert.DoesNotContain(issued.Token, rawContinuation, StringComparison.Ordinal);
        Assert.Contains(preview.Headers.GetValues("Set-Cookie"), value => value.Contains("httponly", StringComparison.OrdinalIgnoreCase)
            && value.Contains("secure", StringComparison.OrdinalIgnoreCase));

        var idempotencyKey = Guid.NewGuid().ToString("D");
        var originalBrowserCookies = $"{csrfCookie}; {continuationCookie}";
        using var acceptedRequest = JsonRequest(HttpMethod.Post, "/api/invitations/accept",
            new { issued.Token, acceptedTerms = true }, originalBrowserCookies);
        acceptedRequest.Headers.Add("RequestVerificationToken", csrf.RequestToken);
        acceptedRequest.Headers.Add("Idempotency-Key", idempotencyKey);
        using var firstResponse = await client.SendAsync(acceptedRequest, Ct);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        using var firstJson = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync(Ct));
        Assert.True(firstJson.RootElement.GetProperty("createdAccount").GetBoolean());
        Assert.Equal(issued.TenantId, firstJson.RootElement.GetProperty("organizationId").GetGuid());

        // El navegador pierde las cookies de respuesta y vuelve a enviar la misma clave y cuerpo.
        using var replayRequest = JsonRequest(HttpMethod.Post, "/api/invitations/accept",
            new { issued.Token, acceptedTerms = true }, originalBrowserCookies);
        replayRequest.Headers.Add("RequestVerificationToken", csrf.RequestToken);
        replayRequest.Headers.Add("Idempotency-Key", idempotencyKey);
        using var replay = await client.SendAsync(replayRequest, Ct);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotent-Replayed")));
        Assert.DoesNotContain(replay.Headers, header => header.Key.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase)
            && header.Value.Any(value => value.Contains("Identity.Application", StringComparison.Ordinal)));

        using var restoredPreviewRequest = JsonRequest(HttpMethod.Post, "/api/invitations/preview", new { token = (string?)null }, originalBrowserCookies);
        restoredPreviewRequest.Headers.Add("RequestVerificationToken", csrf.RequestToken);
        using var restoredPreview = await client.SendAsync(restoredPreviewRequest, Ct);
        Assert.Equal(HttpStatusCode.OK, restoredPreview.StatusCode);
        using var restoredJson = JsonDocument.Parse(await restoredPreview.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Accepted", restoredJson.RootElement.GetProperty("state").GetString());
        var applicationCookie = CookiePair(restoredPreview, ".AspNetCore.Identity.Application");

        using var authorize = new HttpRequestMessage(HttpMethod.Get, BusinessAuthorizePath());
        authorize.Headers.Add("Cookie", applicationCookie);
        using var businessAccess = await client.SendAsync(authorize, Ct);
        Assert.Equal(HttpStatusCode.Redirect, businessAccess.StatusCode);
        var location = businessAccess.Headers.Location!;
        Assert.Equal("https://localhost:5174/auth/callback", location.GetLeftPart(UriPartial.Path));
        Assert.False(string.IsNullOrEmpty(QueryHelpers.ParseQuery(location.Query)["code"].ToString()));

        using var otherBrowser = factory.CreateClient(new()
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false,
        });
        using var otherCsrfResponse = await otherBrowser.GetAsync("/api/auth/external/google/antiforgery", Ct);
        var otherCsrf = await otherCsrfResponse.Content.ReadFromJsonAsync<GoogleSignupAntiforgeryHttpResponse>(Ct);
        var otherCsrfCookie = CookiePair(otherCsrfResponse, "__Host-MtSignupCsrf");
        using var otherPreviewRequest = JsonRequest(HttpMethod.Post, "/api/invitations/preview", new { token = (string?)null }, otherCsrfCookie);
        otherPreviewRequest.Headers.Add("RequestVerificationToken", otherCsrf!.RequestToken);
        using var otherPreview = await otherBrowser.SendAsync(otherPreviewRequest, Ct);
        Assert.Equal(HttpStatusCode.OK, otherPreview.StatusCode);
        using var otherJson = JsonDocument.Parse(await otherPreview.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Invalid", otherJson.RootElement.GetProperty("state").GetString());
        Assert.DoesNotContain(otherPreview.Headers, header => header.Key.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase)
            && header.Value.Any(value => value.Contains("Identity.Application", StringComparison.Ordinal)));

        await using var check = factory.Services.CreateAsyncScope();
        var services = check.ServiceProvider;
        var userId = Assert.Single(await services.GetRequiredService<IUserLookup>()
            .FindVerifiedUsersByEmailAsync(issued.Email, Ct));
        Assert.DoesNotContain(await services.GetRequiredService<IUserTenantAccessReader>().ListForUserAsync(userId, Ct),
            access => access.Kind == TenantKind.Personal);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("email")]
    [InlineData("google")]
    public async Task Acceptance_binds_one_identity_and_never_provisions_a_personal_space(string kind)
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync(kind);
        await using var check = factory.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var usersBefore = await db.Users.CountAsync(Ct);
        var personalBefore = await db.Tenants.CountAsync(row => row.Kind == TenantKind.Personal, Ct);
        var legalBefore = await db.LegalAcceptances.CountAsync(Ct);

        var accepted = await AcceptAsync(issued, issued.RecipientId);

        Assert.True(accepted.Result.IsSuccess);
        Assert.Equal(issued.TenantId, accepted.Result.Value.OrganizationId);
        Assert.Equal(kind == "none", accepted.Result.Value.CreatedAccount);
        var googleAvailable = check.ServiceProvider.GetRequiredService<IGoogleAvailability>().IsEnabled;
        Assert.Equal(kind == "none" || kind == "google" && !googleAvailable,
            accepted.Result.Value.NeedsPersonalLoginMethod);
        Assert.Equal(usersBefore + (kind == "none" ? 1 : 0), await db.Users.CountAsync(Ct));
        Assert.Equal(personalBefore, await db.Tenants.CountAsync(row => row.Kind == TenantKind.Personal, Ct));
        Assert.Equal(legalBefore + (kind == "none" ? 2 : 0), await db.LegalAcceptances.CountAsync(Ct));
        using var tenantScope = check.ServiceProvider.GetRequiredService<ITenantScope>().Enter(issued.TenantId);
        var row = await check.ServiceProvider.GetRequiredService<IInvitationReader>().FindByIdAsync(issued.Id, Ct);
        Assert.NotNull(row);
        Assert.Equal(InvitationStatus.Accepted, row.Status);
        Assert.Equal(MemberStatus.Active, row.MemberStatus);
        var identity = Assert.Single(await db.LoginMethods.AsNoTracking()
            .Where(method => method.Type == LoginMethodType.Email && method.Value == issued.Email.Value).ToArrayAsync(Ct));
        Assert.Equal(row.AcceptedByUserId, identity.UserId);
        Assert.NotNull(identity.VerifiedAtUtc);
        Assert.Equal(kind == "email" ? null : (Guid?)issued.TenantId, identity.InvitationOriginTenantId);
        Assert.Equal(kind != "google", identity.IsPrimary);
        if (kind == "google")
        {
            var googleMethod = Assert.Single(await db.LoginMethods.AsNoTracking()
                .Where(method => method.Type == LoginMethodType.Google && method.UserId == identity.UserId).ToArrayAsync(Ct));
            Assert.Null(googleMethod.InvitationOriginTenantId);
            Assert.Null(googleMethod.ManagedByTenantId);
        }
        Assert.Equal(kind == "none", row.BootstrapNonceHash is not null);
        var accesses = await check.ServiceProvider.GetRequiredService<IUserTenantAccessReader>().ListForUserAsync(identity.UserId, Ct);
        Assert.Equal(MemberStatus.Active, Assert.Single(accesses, access => access.TenantId == issued.TenantId).MemberStatus);
        Assert.DoesNotContain(accesses, access => access.Kind == TenantKind.Personal);
        Assert.Equal(kind == "none", accepted.Cookies.Any(cookie => cookie.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Verified_personal_backup_removes_the_warning_after_invitation_acceptance()
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync("none");
        var accepted = await AcceptAsync(issued, null);
        Assert.True(accepted.Result.Value.NeedsPersonalLoginMethod);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var userId = Assert.Single(await services.GetRequiredService<IUserLookup>().FindVerifiedUsersByEmailAsync(issued.Email, Ct));
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
        {
            var own = LoginMethod.CreateEmail(userId, Email.Create($"backup-{Guid.NewGuid():N}@example.test").Value);
            own.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            services.GetRequiredService<ILoginMethodRepository>().Add(own);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(await services.GetRequiredService<LoginMethodAvailabilityPolicy>().HasPersonalBackupAsync(userId,
            await services.GetRequiredService<ILoginMethodReader>().ListByUserIdAsync(userId, Ct), Ct));
        var preview = await PreviewAsync(issued, null, userId);
        Assert.Equal(InvitationPreviewState.Accepted, preview.Result.Value.State);
        Assert.False(preview.Result.Value.NeedsPersonalLoginMethod);
    }

    [Fact]
    public async Task Account_registered_after_an_unbound_invitation_is_deleted_and_the_pending_invitation_is_revoked()
    {
        using var client = factory.CreateClient(new()
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var issued = await IssueAsync("none");
        var account = await AccountJourney.RegisterAsync(factory, client, Ct, issued.Email);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            Assert.DoesNotContain(await services.GetRequiredService<IUserTenantAccessReader>().ListForUserAsync(account.UserId, Ct),
                access => access.TenantId == issued.TenantId);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var user = await services.GetRequiredService<ApplicationDbContext>().Users.SingleAsync(row => row.Id == account.UserId, ct);
                Assert.True(user.RequestDeletion("Test", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-31), 30).IsSuccess);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        await ActivatorUtilities.CreateInstance<AccountDeletionWorker>(factory.Services).RunOnceAsync(Ct);
        await using var check = factory.Services.CreateAsyncScope();
        using var tenant = check.ServiceProvider.GetRequiredService<ITenantScope>().Enter(issued.TenantId);
        var row = await check.ServiceProvider.GetRequiredService<IInvitationReader>().FindByIdAsync(issued.Id, Ct);
        Assert.Equal(InvitationStatus.Revoked, row!.Status);
        Assert.Null(row.MemberUserId);
        Assert.False(await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().LoginMethods.AnyAsync(method => method.UserId == account.UserId, Ct));
    }

    // KAN-301: la baja ya limpió esta organización y sigue con otras; una invitación nueva al correo no queda atada a la
    // cuenta que se está borrando y, terminada la baja, la acepta una cuenta nueva del mismo correo.
    [Fact]
    public async Task Invitation_after_the_deletion_cleaned_the_organization_is_not_bound_to_the_account_being_deleted()
    {
        using var client = factory.CreateClient();
        AccountDeletionWork? work = null;
        var issued = await IssueAsync("email", async (tenantId, recipientId) =>
            work = await StartDeletionAndCleanAsync(recipientId!.Value, tenantId));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(issued.TenantId);
            var row = await scope.ServiceProvider.GetRequiredService<IInvitationReader>().FindByIdAsync(issued.Id, Ct);
            Assert.Equal(InvitationStatus.Pending, row!.Status);
            Assert.Null(row.MemberUserId);
        }
        await using (var scope = factory.Services.CreateAsyncScope())
            Assert.True((await scope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>()
                .CompleteAsync(work!, Ct)).IsSuccess);

        var accepted = await AcceptAsync(issued, null);

        Assert.True(accepted.Result.IsSuccess);
        Assert.True(accepted.Result.Value.CreatedAccount);
        await using var check = factory.Services.CreateAsyncScope();
        var identity = Assert.Single(await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().LoginMethods
            .AsNoTracking().Where(method => method.Type == LoginMethodType.Email && method.Value == issued.Email.Value)
            .ToArrayAsync(Ct));
        Assert.NotEqual(issued.RecipientId, identity.UserId);
    }

    [Theory]
    [InlineData("email")]
    [InlineData("google")]
    public async Task Shared_email_invitation_is_accepted_by_the_account_that_is_not_being_deleted(string survivorKind)
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync(survivorKind);
        var deleting = await CreateAccountAsync(issued.Email, google: survivorKind == "email");
        await StartDeletionAsync(deleting);

        var preview = await PreviewAsync(issued, null, issued.RecipientId);
        Assert.Equal(InvitationPreviewState.Ready, preview.Result.Value.State);
        var accepted = await AcceptAsync(issued, issued.RecipientId);

        Assert.True(accepted.Result.IsSuccess);
        Assert.False(accepted.Result.Value.CreatedAccount);
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(issued.TenantId);
        var row = await scope.ServiceProvider.GetRequiredService<IInvitationReader>().FindByIdAsync(issued.Id, Ct);
        Assert.Equal(InvitationStatus.Accepted, row!.Status);
        Assert.Equal(issued.RecipientId, row.AcceptedByUserId);
        // El correo de la cuenta en baja sigue siendo suyo: quien acepta no lo toma.
        var emailOwner = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().LoginMethods.AsNoTracking()
            .Where(method => method.Type == LoginMethodType.Email && method.Value == issued.Email.Value)
            .Select(method => method.UserId).SingleAsync(Ct);
        Assert.Equal(survivorKind == "email" ? issued.RecipientId : deleting, emailOwner);
    }

    // Lo que deja el reclamo del worker y la limpieza de una organización, sin pasar por la fila de bajas que comparten
    // los demás tests de esta base.
    private async Task<AccountDeletionWork> StartDeletionAndCleanAsync(Guid userId, Guid tenantId)
    {
        var leaseId = await StartDeletionAsync(userId);
        await using var scope = factory.Services.CreateAsyncScope();
        var tenant = new AccountDeletionTenant(tenantId, TenantKind.Business);
        var work = new AccountDeletionWork(userId, leaseId, [tenant]);
        Assert.True((await scope.ServiceProvider.GetRequiredService<IAccountDeletionProcessingService>()
            .ProcessTenantAsync(work, tenant, Ct)).IsSuccess);
        return work;
    }

    // El reclamo del worker: la baja vencida y su lease, como si ya hubiera empezado a limpiar.
    private async Task<Guid> StartDeletionAsync(Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var leaseId = Guid.CreateVersion7();
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var user = await db.Users.SingleAsync(row => row.Id == userId, ct);
            Assert.True(user.RequestDeletion("Test", nowUtc.AddDays(-31), 30).IsSuccess);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        await db.Database.ExecuteSqlAsync($"""
            UPDATE identity."AspNetUsers" SET "DeletionLeaseId" = {leaseId}, "DeletionLeaseExpiresAtUtc" = {nowUtc.AddMinutes(15)}
            WHERE "Id" = {userId}
            """, Ct);
        return leaseId;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Existing_account_requires_its_own_session_and_is_never_logged_in_by_the_link(bool otherSession)
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync("email");
        Guid? current = otherSession ? await CreateAccountAsync(Email.Create($"other-{Guid.NewGuid():N}@example.test").Value) : null;

        var accepted = await AcceptAsync(issued, current);

        Assert.Equal(otherSession ? InvitationErrors.WrongAccount : InvitationErrors.SignInRequired, accepted.Result.Error);
        Assert.DoesNotContain(accepted.Cookies, cookie => cookie.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal));
        await AssertPendingAsync(issued);
    }

    [Fact]
    public async Task New_identity_requires_legal_consent_before_writing()
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync("none");
        var accepted = await AcceptAsync(issued, null, acceptedTerms: false);
        Assert.IsType<ValidationError>(accepted.Result.Error);
        await AssertPendingAsync(issued);
    }

    [Fact]
    public async Task Account_registered_between_preview_and_accept_requires_sign_in_instead_of_a_duplicate()
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync("none");
        var preview = await PreviewAsync(issued, null);
        Assert.Equal(InvitationPreviewState.NoAccount, preview.Result.Value.State);
        var continuation = preview.Cookies.Single(cookie => cookie.StartsWith("__Host-MtInvitation=", StringComparison.Ordinal));
        await CreateAccountAsync(issued.Email);
        var accepted = await AcceptAsync(issued, null, continuation: continuation, sendToken: false);
        Assert.Equal(InvitationErrors.SignInRequired, accepted.Result.Error);
        await AssertPendingAsync(issued);
    }

    [Fact]
    public async Task Invitation_recovers_an_unverified_foreign_email_without_binding_the_foreign_identity()
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync("none");
        var foreign = await CreateAccountAsync(Email.Create($"foreign-{Guid.NewGuid():N}@example.test").Value);
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                scope.ServiceProvider.GetRequiredService<ILoginMethodRepository>().Add(LoginMethod.CreateEmail(foreign, issued.Email));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        var accepted = await AcceptAsync(issued, null);
        Assert.True(accepted.Result.IsSuccess);
        await using var check = factory.Services.CreateAsyncScope();
        var method = Assert.Single(await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().LoginMethods
            .AsNoTracking().Where(row => row.Type == LoginMethodType.Email && row.Value == issued.Email.Value).ToArrayAsync(Ct));
        Assert.NotEqual(foreign, method.UserId);
        Assert.NotNull(method.VerifiedAtUtc);
    }

    [Fact]
    public async Task Simultaneous_accepts_have_one_winner_one_identity_and_two_legal_acceptances()
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync("none");
        await using var check = factory.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var usersBefore = await db.Users.CountAsync(Ct);
        var legalBefore = await db.LegalAcceptances.CountAsync(Ct);

        var results = await Task.WhenAll(AcceptAsync(issued, null), AcceptAsync(issued, null));

        Assert.Single(results, result => result.Result.IsSuccess);
        Assert.Equal(InvitationErrors.AlreadyUsed, Assert.Single(results, result => result.Result.IsFailure).Result.Error);
        Assert.Equal(usersBefore + 1, await db.Users.CountAsync(Ct));
        Assert.Equal(legalBefore + 2, await db.LegalAcceptances.CountAsync(Ct));
    }

    [Fact]
    public async Task Lost_accept_response_can_restore_only_the_original_new_identity_browser()
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync("none");
        var accepted = await AcceptAsync(issued, null);
        Assert.True(accepted.Result.IsSuccess);

        var original = await PreviewAsync(issued, accepted.ContinuationCookie);
        var other = await PreviewAsync(issued, null);

        Assert.Equal(InvitationPreviewState.Accepted, original.Result.Value.State);
        Assert.Contains(original.Cookies, cookie => cookie.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal));
        Assert.Equal(InvitationPreviewState.Invalid, other.Result.Value.State);
        Assert.DoesNotContain(other.Cookies, cookie => cookie.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ambiguous_verified_email_owners_cannot_choose_or_create_an_identity()
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync("email");
        await CreateAccountAsync(issued.Email, google: true);
        var accepted = await AcceptAsync(issued, issued.RecipientId);
        Assert.Equal(InvitationErrors.WrongAccount, accepted.Result.Error);
        await AssertPendingAsync(issued);
    }

    [Theory]
    [InlineData("Suspended")]
    [InlineData("PendingDeletion")]
    [InlineData("Deleted")]
    public async Task Inactive_identity_cannot_accept_or_be_duplicated(string state)
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync("email");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var user = await services.GetRequiredService<ApplicationDbContext>().Users.SingleAsync(row => row.Id == issued.RecipientId, ct);
                var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
                Assert.True((state == "Suspended" ? user.Suspend() : user.RequestDeletion("Test", nowUtc.AddDays(-31), 30)).IsSuccess);
                if (state == "Deleted") Assert.True(user.CompleteDeletion(nowUtc).IsSuccess);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        var accepted = await AcceptAsync(issued, issued.RecipientId);
        Assert.Equal(state == "PendingDeletion" ? AccountErrors.PendingDeletion : AccountErrors.Suspended, accepted.Result.Error);
        await AssertPendingAsync(issued);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("suspended")]
    public async Task Acceptance_rechecks_invitation_and_organization_before_writing(string changed)
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync("none");
        await using (var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, issued.TenantId, Ct))
        {
            var sql = changed switch
            {
                "expired" => "UPDATE tenant.\"Invitations\" SET \"ExpiresAtUtc\" = @now WHERE \"Id\" = @id",
                "revoked" => "UPDATE tenant.\"Invitations\" SET \"Status\" = 'Revoked' WHERE \"Id\" = @id",
                _ => "UPDATE platform.\"Tenants\" SET \"Status\" = 'Suspended' WHERE \"Id\" = @id",
            };
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("id", changed == "suspended" ? issued.TenantId : issued.Id);
            command.Parameters.AddWithValue("now", factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddSeconds(-1));
            await command.ExecuteNonQueryAsync(Ct);
        }
        // El navegador conserva el enlace original aunque cambie el estado antes del POST.
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Scheme = "https";
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = context;
        try
        {
            var accepted = await services.GetRequiredService<IInvitationService>().AcceptAsync(new(issued.Token, true), Ct);
            Assert.Equal(changed switch { "expired" => InvitationErrors.Expired, "revoked" => InvitationErrors.Invalid, _ => TenantErrors.Suspended }, accepted.Error);
        }
        finally { accessor.HttpContext = null; }
    }

    [Fact]
    public async Task Bootstrap_grant_expiry_does_not_restore_a_session_even_with_the_original_cookie()
    {
        using var client = factory.CreateClient();
        var issued = await IssueAsync("none");
        var accepted = await AcceptAsync(issued, null);
        Assert.True(accepted.Result.IsSuccess);
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, issued.TenantId, Ct);
        await using var command = new NpgsqlCommand("UPDATE tenant.\"Invitations\" SET \"AcceptedAtUtc\" = @earlier WHERE \"Id\" = @id", connection);
        command.Parameters.AddWithValue("id", issued.Id);
        command.Parameters.AddWithValue("earlier", factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-6));
        await command.ExecuteNonQueryAsync(Ct);

        var preview = await PreviewAsync(issued, accepted.ContinuationCookie);

        Assert.Equal(InvitationPreviewState.Invalid, preview.Result.Value.State);
        Assert.DoesNotContain(preview.Cookies, cookie => cookie.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_platform_operator_cannot_accept_an_organization_invitation()
    {
        // ADR 0042: un operador nunca entra a una organización. Quien invita no se entera (ADR 0041); el rechazo es al aceptar.
        var issued = await IssueAsync("existing");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await services.GetRequiredService<IUserRepository>().SetPlatformOperatorAsync(issued.RecipientId!.Value, true, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        var accepted = await AcceptAsync(issued, issued.RecipientId);

        Assert.True(accepted.Result.IsFailure);
        Assert.Equal(InvitationErrors.PlatformOperatorCode, accepted.Result.Error.Code);
        await AssertPendingAsync(issued);
    }

    private async Task AssertPendingAsync(Issued issued)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(issued.TenantId);
        var row = await scope.ServiceProvider.GetRequiredService<IInvitationReader>().FindByIdAsync(issued.Id, Ct);
        Assert.Equal(InvitationStatus.Pending, row!.Status);
        Assert.Equal(MemberStatus.Invited, row.MemberStatus);
    }

    private static HttpRequestMessage JsonRequest(HttpMethod method, string path, object body, string cookies)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Cookie", cookies);
        return request;
    }

    private static string CookiePair(HttpResponseMessage response, string name) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith($"{name}=", StringComparison.Ordinal)).Split(';', 2)[0];

    private static string BusinessAuthorizePath() =>
        "/connect/authorize?client_id=web&response_type=code" +
        "&redirect_uri=https%3A%2F%2Flocalhost%3A5174%2Fauth%2Fcallback" +
        "&scope=openid%20profile%20email%20api" +
        "&code_challenge=AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
        "&code_challenge_method=S256&access=business";

    private async Task<(Result<AcceptInvitationResponse> Result, string[] Cookies, string ContinuationCookie)> AcceptAsync(
        Issued issued, Guid? currentUserId, bool acceptedTerms = true, string? continuation = null, bool sendToken = true)
    {
        if (continuation is null)
        {
            var preview = await PreviewAsync(issued, null, currentUserId);
            continuation = preview.Cookies.Single(cookie => cookie.StartsWith("__Host-MtInvitation=", StringComparison.Ordinal));
        }
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Scheme = "https";
        context.Request.Headers.Cookie = continuation.Split(';')[0];
        if (currentUserId is { } current)
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", current.ToString())], "Integration"));
        accessor.HttpContext = context;
        try
        {
            var service = services.GetRequiredService<IInvitationService>();
            var accepted = await service.AcceptAsync(new AcceptInvitationRequest(sendToken ? issued.Token : null, acceptedTerms), Ct);
            return (accepted, context.Response.Headers.SetCookie.Select(value => value!).ToArray(), continuation.Split(';')[0]);
        }
        finally { accessor.HttpContext = null; }
    }

    private async Task<(Result<InvitationPreviewResponse> Result, string[] Cookies)> PreviewAsync(Issued issued, string? cookie,
        Guid? currentUserId = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Scheme = "https";
        if (currentUserId is { } current)
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", current.ToString())], "Integration"));
        if (cookie is not null) context.Request.Headers.Cookie = cookie;
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = context;
        try
        {
            var preview = await services.GetRequiredService<IInvitationService>()
                .PreviewAsync(new PreviewInvitationRequest(cookie is null ? issued.Token : null), Ct);
            return (preview, context.Response.Headers.SetCookie.Select(value => value!).ToArray());
        }
        finally { accessor.HttpContext = null; }
    }

    private async Task<Issued> IssueAsync(string recipientKind, Func<Guid, Guid?, Task>? beforeIssue = null)
    {
        // Primero la seed: así los documentos legales de prueba de abajo nunca reemplazan a los reales, que leen
        // MeTests y LegalAcceptanceTests cuando corren después en la misma base.
        await factory.Services.SeedDatabaseAsync(Ct);
        var email = Email.Create($"accept-{Guid.NewGuid():N}@example.test").Value;
        Guid? recipient = recipientKind == "none" ? null : await CreateAccountAsync(email, recipientKind == "google");
        var inviter = await CreateAccountAsync(Email.Create($"inviter-{Guid.NewGuid():N}@example.test").Value);
        var tenant = Tenant.CreateBusiness("Invitations acceptance", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        var uow = services.GetRequiredService<IUnitOfWork>();
        await uow.ExecuteInTransactionAsync(ct =>
        {
            services.GetRequiredService<TenantSpaceProvisioner>().Stage(tenant,
                TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [inviter]);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        await uow.ExecuteInTransactionAsync(async ct =>
        {
            var legal = services.GetRequiredService<ILegalRepository>();
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            foreach (var kind in Enum.GetValues<LegalDocumentKind>())
                if (await legal.GetCurrentDocumentAsync(kind, nowUtc, ct) is null)
                {
                    var document = LegalDocument.Create(kind, 1, nowUtc.AddDays(-1));
                    legal.AddDocument(document);
                    legal.AddContent(LegalDocumentContent.Create(document.Id, "es-AR", "Documento del test de invitaciones."));
                    legal.AddContent(LegalDocumentContent.Create(document.Id, "en-US", "Invitation test document."));
                }
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        if (beforeIssue is not null) await beforeIssue(tenant.Id, recipient);
        var outboxIdsBeforeIssue = await services.GetRequiredService<ApplicationDbContext>().OutboxMessages
            .Select(row => row.Id).ToArrayAsync(Ct);
        var issued = await uow.ExecuteInTransactionAsync(ct => services.GetRequiredService<InvitationIssuer>()
            .IssueAsync(new IssueInvitationRequest(email, inviter, InvitationChannel.Email), ct), CommitPolicy.OnSuccess, Ct);
        Assert.True(issued.IsSuccess);
        var outbox = await services.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .SingleAsync(row => !outboxIdsBeforeIssue.Contains(row.Id), Ct);
        var message = JsonSerializer.Deserialize<EmailMessage>(services.GetRequiredService<IPayloadProtector>().Unprotect(outbox.EncryptedPayload))!;
        var token = Regex.Match(message.TextBody, @"/invitacion#(?<token>[A-Za-z0-9_-]+)").Groups["token"].Value;
        Assert.NotEmpty(token);
        return new Issued(tenant.Id, issued.Value, email, token, recipient);
    }

    private async Task<Guid> CreateAccountAsync(Email email, bool google = false)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var created = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var user = await services.GetRequiredService<IUserRepository>().CreateAsync("Persona real", "es-AR", "America/Argentina/Buenos_Aires", ct);
            var method = google ? LoginMethod.CreateGoogle(user.Id, $"google-{Guid.NewGuid():N}", email) : LoginMethod.CreateEmail(user.Id, email);
            method.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            Assert.True(method.MakePrimary().IsSuccess);
            services.GetRequiredService<ILoginMethodRepository>().Add(method);
            if (!google) await services.GetRequiredService<IUserRepository>().SetPrimaryEmailAsync(user.Id, email, ct);
            return Result.Success(user.Id);
        }, CommitPolicy.OnSuccess, Ct);
        return created.Value;
    }

    private sealed record Issued(Guid TenantId, Guid Id, Email Email, string Token, Guid? RecipientId)
    {
        public override string ToString() => "Issued [redacted]";
    }
}
