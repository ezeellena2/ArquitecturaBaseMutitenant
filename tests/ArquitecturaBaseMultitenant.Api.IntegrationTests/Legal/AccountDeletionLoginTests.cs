using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal;

/// <summary>
/// Comprueba la prueba de ingreso de una cuenta con baja pendiente y su cancelación. Conserva el retorno
/// elegido y evita emitir sesión o reutilizar la prueba antes de cancelar.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AccountDeletionLoginTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_proof_from_another_account_cannot_cancel_the_requested_account_or_change_its_return()
    {
        using var provedClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var otherClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var proved = await AccountJourney.RegisterAsync(factory, provedClient, Ct);
        var other = await AccountJourney.RegisterAsync(factory, otherClient, Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var tokens = services.GetRequiredService<ISecureTokenGenerator>();
        var secret = tokens.Generate();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var users = services.GetRequiredService<IUserRepository>();
            await users.RequestDeletionAsync(proved.UserId, "Prueba", now, 30, ct);
            await users.RequestDeletionAsync(other.UserId, "Prueba", now, 30, ct);
            services.GetRequiredService<IAccountDeletionCancelTicketRepository>().Add(
                AccountDeletionCancelTicket.Issue(proved.UserId, tokens.Hash(secret), now, "/invitacion"));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        using var cancelled = await AccountJourney.PostAsync(otherClient, "/api/auth/deletion/cancel",
            new { cancelTicket = secret, userId = other.UserId, returnUrl = "//other.test" }, Ct);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        using var body = await cancelled.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal("/invitacion", body!.RootElement.GetProperty("returnUrl").GetString());
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(ArquitecturaBaseMultitenant.Domain.Users.UserStatus.Active,
            (await db.Users.AsNoTracking().SingleAsync(user => user.Id == proved.UserId, Ct)).Status);
        Assert.Equal(ArquitecturaBaseMultitenant.Domain.Users.UserStatus.PendingDeletion,
            (await db.Users.AsNoTracking().SingleAsync(user => user.Id == other.UserId, Ct)).Status);
    }

    [Theory]
    [InlineData("consumer")]
    [InlineData("business")]
    [InlineData("invitation")]
    public async Task Code_proves_pending_account_without_session_and_preserves_the_selected_door(string access)
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var clock = new FakeTimeProvider(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        clock.Advance(TimeSpan.FromMinutes(2));
        using (var deletion = await AccountJourney.PostAsync(client, "/api/me/deletion", new { reason = "Prueba de gracia" }, Ct))
            Assert.Equal(HttpStatusCode.OK, deletion.StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        using var requested = await AccountJourney.PostAsync(client, "/api/auth/login-code", new { email = account.Email.Value }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await PickupCodeReader.ReadAsync(host.Services, account.Email.Value, Ct);
        var returnUrl = access == "invitation" ? "/invitacion" : "/connect/authorize?client_id=web&access=" + access;
        using var verified = await AccountJourney.PostAsync(client, "/api/auth/login-code/verify",
            new { email = account.Email.Value, code, returnUrl }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, verified.StatusCode);
        using var problem = await verified.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        var body = problem!.RootElement;
        Assert.Equal("Identity.Account.PendingDeletion", body.GetProperty("code").GetString());
        var cancelTicket = body.GetProperty("cancelTicket").GetString();
        Assert.True(ISecureTokenGenerator.HasTokenFormat(cancelTicket));
        Assert.Equal(returnUrl, body.GetProperty("returnUrl").GetString());
        Assert.True(body.GetProperty("scheduledForUtc").GetDateTime() > clock.GetUtcNow().UtcDateTime);
        Assert.False(verified.Headers.Contains("Set-Cookie"));
        await using var checkedScope = host.Services.CreateAsyncScope();
        var checkedServices = checkedScope.ServiceProvider;
        var ticket = await checkedServices.GetRequiredService<ApplicationDbContext>().AccountDeletionCancelTickets.AsNoTracking()
            .SingleAsync(row => row.TokenHash == checkedServices.GetRequiredService<ISecureTokenGenerator>().Hash(cancelTicket!), Ct);
        Assert.Equal(account.UserId, ticket.UserId);
        Assert.Equal(returnUrl, ticket.ReturnUrl);
        Assert.Equal(TimeSpan.FromMinutes(5), ticket.ExpiresAtUtc - ticket.IssuedAtUtc);
    }

    /// <summary>
    /// El correo «Pediste borrar tu cuenta» que quedó en reintento ya no dice la verdad cuando se cancela la baja: se retira antes
    /// de encolar el de la cancelación, la haya pedido la persona con cualquiera de sus accesos o la haya iniciado Plataforma. El que
    /// está saliendo en ese momento puede llegar, pero no se reintenta después.
    /// </summary>
    [Theory]
    [InlineData("consumer", false)]
    [InlineData("consumer", true)]
    [InlineData("business", false)]
    [InlineData("platform", false)]
    public async Task Cancelling_withdraws_the_deletion_notice_still_waiting_and_only_the_cancellation_goes_out(string access, bool beingSent)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await RequestDeletionAsync(access, client, account);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var secrets = services.GetRequiredService<ISecureTokenGenerator>();
        var secret = secrets.Generate();
        var lease = Guid.CreateVersion7();
        var notice = await db.OutboxMessages.SingleAsync(message => message.UserId == account.UserId
            && message.Status == OutboxStatus.Pending, Ct);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.Equal(OutboxClaimResult.Claimed, notice.TryClaim(lease, nowUtc, TimeSpan.FromMinutes(5), 5));
            if (!beingSent)
                Assert.True(notice.TryComplete(lease, OutboxAttemptOutcome.Retry, null, "Email.Smtp.NotSent", nowUtc, TimeSpan.FromMinutes(1), 5));
            services.GetRequiredService<IAccountDeletionCancelTicketRepository>().Add(
                AccountDeletionCancelTicket.Issue(account.UserId, secrets.Hash(secret), nowUtc, "/invitacion"));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        client.DefaultRequestHeaders.Authorization = null;
        using (var cancelled = await AccountJourney.PostAsync(client, "/api/auth/deletion/cancel", new { cancelTicket = secret }, Ct))
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        if (beingSent)
            Assert.True((await services.GetRequiredService<IOutboxDispatchService>().CompleteAsync(notice.Id, lease,
                OutboxDeliveryReceipt.Rejected("Email.Smtp.NotSent", retryable: true), Ct)).IsSuccess);

        db.ChangeTracker.Clear();
        var withdrawn = await db.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == notice.Id, Ct);
        Assert.Equal((OutboxStatus.Cancelled, (DateTime?)null, string.Empty), (withdrawn.Status, withdrawn.NextAttemptAtUtc, withdrawn.EncryptedPayload));
        var waiting = Assert.Single(await db.OutboxMessages.AsNoTracking()
            .Where(message => message.UserId == account.UserId && message.NextAttemptAtUtc != null).ToArrayAsync(Ct));
        var email = JsonSerializer.Deserialize<EmailMessage>(services.GetRequiredService<IPayloadProtector>().Unprotect(waiting.EncryptedPayload))!;
        Assert.Equal("Cancelaste el borrado de tu cuenta", email.Subject);
    }

    /// <summary>
    /// La cuenta que se queda no pierde lo que le llegó durante la gracia y todavía no salió: la invitación de una organización y el
    /// código que pidió desde otro dispositivo.
    /// </summary>
    [Fact]
    public async Task Cancelling_keeps_the_invitation_and_the_code_that_are_still_waiting()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var ownerClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var owner = await AccountJourney.RegisterAsync(factory, ownerClient, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, owner, "Invita durante la gracia", Ct);
        await AccountJourney.AuthorizeAsync(ownerClient, "business", Ct, organization);
        await RequestDeletionAsync("consumer", client, account);
        using (var invited = await AccountJourney.PostAsync(ownerClient, "/api/users/invitations",
            new { email = account.Email.Value, roleIds = Array.Empty<Guid>(), companies = Array.Empty<object>() }, Ct))
            Assert.True(invited.StatusCode == HttpStatusCode.Created, await invited.Content.ReadAsStringAsync(Ct));
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var invitation = await db.OutboxMessages.AsNoTracking().SingleAsync(message => message.UserId == account.UserId
            && message.TenantId == organization, Ct);

        var code = await CancelWithWaitingAsync(services, client, account.UserId, OutboxPriority.Reply);

        var kept = await db.OutboxMessages.AsNoTracking().Where(message => message.Id == invitation.Id || message.Id == code.Id)
            .ToDictionaryAsync(message => message.Id, message => (message.Status, message.EncryptedPayload), Ct);
        Assert.Equal((OutboxStatus.Pending, invitation.EncryptedPayload), kept[invitation.Id]);
        Assert.Equal((OutboxStatus.Pending, code.EncryptedPayload), kept[code.Id]);
    }

    /// <summary>
    /// Un aviso de «Recuperar mi cuenta» también es de la cuenta y va sin organización, pero no anuncia la baja: si quedó en reintento
    /// durante la gracia, sale igual.
    /// </summary>
    [Fact]
    public async Task Cancelling_keeps_a_security_notice_that_came_after_the_request()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await RequestDeletionAsync("consumer", client, account);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        // La pidió ayer.
        Assert.Equal(1, await db.Users.Where(user => user.Id == account.UserId).ExecuteUpdateAsync(set => set.SetProperty(
            user => user.DeletionRequestedAtUtc, user => user.DeletionRequestedAtUtc!.Value.AddDays(-1)), Ct));

        var notice = await CancelWithWaitingAsync(scope.ServiceProvider, client, account.UserId, OutboxPriority.Notice);

        var kept = await db.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == notice.Id, Ct);
        Assert.Equal((OutboxStatus.Pending, notice.EncryptedPayload), (kept.Status, kept.EncryptedPayload));
    }

    /// <summary>
    /// Cancela la baja con un mensaje de la cuenta en la cola, sin organización. Va por un canal que nadie despacha: otra prueba de la
    /// misma base no lo toma.
    /// </summary>
    private static async Task<OutboxMessage> CancelWithWaitingAsync(IServiceProvider services, HttpClient client, Guid userId,
        OutboxPriority priority)
    {
        var secrets = services.GetRequiredService<ISecureTokenGenerator>();
        var secret = secrets.Generate();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var waiting = OutboxMessage.Enqueue("test", "waiting", nowUtc, userId, priority: priority, discardAfterUtc: nowUtc.AddMinutes(10));
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().OutboxMessages.Add(waiting);
            services.GetRequiredService<IAccountDeletionCancelTicketRepository>().Add(
                AccountDeletionCancelTicket.Issue(userId, secrets.Hash(secret), nowUtc, "/invitacion"));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        client.DefaultRequestHeaders.Authorization = null;
        using var cancelled = await AccountJourney.PostAsync(client, "/api/auth/deletion/cancel", new { cancelTicket = secret }, Ct);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        return waiting;
    }

    /// <summary>La baja que pide la persona con ese acceso, o la que inicia un operador.</summary>
    private async Task RequestDeletionAsync(string access, HttpClient client, AccountJourney account)
    {
        using var otherClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        if (access == "platform")
        {
            var operatorAccount = await AccountJourney.RegisterAsync(factory, otherClient, Ct);
            await PlatformOperators.GrantAsync(factory.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
            await AccountJourney.AuthorizeAsync(otherClient, access, Ct);
            using var started = await PlatformJourney.PostAsync(otherClient, $"/api/platform/accounts/{account.UserId:D}/deletion",
                new { reason = "Pedido legal" }, Ct);
            Assert.Equal(HttpStatusCode.NoContent, started.StatusCode);
            return;
        }

        if (access == "business")
        {
            var owner = await AccountJourney.RegisterAsync(factory, otherClient, Ct);
            var organization = await OrganizationJourney.StageAsync(factory, owner, "Pide la baja desde acá", Ct);
            await OrganizationJourney.AddActiveMemberAsync(factory, organization, account.UserId, Ct);
            await AccountJourney.AuthorizeAsync(client, access, Ct, organization);
        }

        using var requested = await AccountJourney.PostAsync(client, "/api/me/deletion", new { reason = "Prueba de avisos" }, Ct);
        Assert.Equal(HttpStatusCode.OK, requested.StatusCode);
    }

    [Theory]
    [InlineData("consumer")]
    [InlineData("business")]
    [InlineData("invitation")]
    [InlineData("platform")]
    public async Task Cancellation_uses_the_proved_account_and_return_door_and_rejects_replay(string access)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        if (access == "platform")
            await PlatformOperators.GrantAsync(factory.Services, account.UserId, PlatformOperators.All, Ct);
        var oldToken = client.DefaultRequestHeaders.Authorization;
        var returnUrl = access == "invitation" ? "/invitacion" : "/connect/authorize?client_id=web&access=" + access;
        string secret;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var secrets = services.GetRequiredService<ISecureTokenGenerator>();
            secret = secrets.Generate();
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await services.GetRequiredService<IUserRepository>().RequestDeletionAsync(account.UserId, "Prueba", nowUtc, 30, ct);
                await services.GetRequiredService<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity.ISignInService>()
                    .RevokeSessionsAsync(account.UserId, ct);
                services.GetRequiredService<IAccountDeletionCancelTicketRepository>().Add(AccountDeletionCancelTicket.Issue(account.UserId, secrets.Hash(secret), nowUtc, returnUrl));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        client.DefaultRequestHeaders.Authorization = null;
        using var cancelled = await AccountJourney.PostAsync(client, "/api/auth/deletion/cancel", new { cancelTicket = secret }, Ct);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        using var body = await cancelled.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(returnUrl, body!.RootElement.GetProperty("returnUrl").GetString());
        var cookie = access == "platform" ? ".AspNetCore.Identity.Platform=" : ".AspNetCore.Identity.Application=";
        Assert.Contains(cancelled.Headers.GetValues("Set-Cookie"), value => value.StartsWith(cookie, StringComparison.Ordinal));
        using var replay = await AccountJourney.PostAsync(client, "/api/auth/deletion/cancel", new { cancelTicket = secret }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, replay.StatusCode);
        client.DefaultRequestHeaders.Authorization = oldToken;
        using var oldSession = await client.GetAsync("/api/me", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);
        await using var checkedScope = factory.Services.CreateAsyncScope();
        var row = await checkedScope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(account.UserId, Ct);
        Assert.Equal(ArquitecturaBaseMultitenant.Domain.Users.UserStatus.Active, row!.Status);
        Assert.Null(row.DeletionScheduledForUtc);
        Assert.Null((await checkedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking()
            .SingleAsync(user => user.Id == account.UserId, Ct)).DeletionReason);
    }

    /// <summary>
    /// No se cancela con una prueba vencida, con el plazo cumplido ni con la baja empezada. Lo último pasa si el reloj de esta copia atrasa:
    /// otra ya la tomó y pudo limpiar una organización, así que devolver la cuenta la dejaría sin una parte de sus datos.
    /// </summary>
    [Theory]
    [InlineData("ticket")]
    [InlineData("grace")]
    [InlineData("started")]
    public async Task Cancellation_rejects_expired_ticket_expired_grace_or_a_started_deletion_without_changing_state(string reason)
    {
        var expiredTicket = reason == "ticket";
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var secrets = services.GetRequiredService<ISecureTokenGenerator>();
        var secret = secrets.Generate();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await services.GetRequiredService<IUserRepository>().RequestDeletionAsync(account.UserId, "Prueba",
                reason == "grace" ? nowUtc.AddDays(-31) : nowUtc, 30, ct);
            services.GetRequiredService<IAccountDeletionCancelTicketRepository>().Add(AccountDeletionCancelTicket.Issue(account.UserId, secrets.Hash(secret), expiredTicket ? nowUtc.AddMinutes(-6) : nowUtc,
                "/connect/authorize?client_id=web&access=consumer"));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        if (reason == "started")
        {
            var dueUtc = nowUtc.AddDays(30);
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct => Result.Success(await services
                .GetRequiredService<IAccountDeletionRepository>().ClaimAsync(account.UserId, Guid.CreateVersion7(), dueUtc, dueUtc.AddMinutes(15), ct)),
                CommitPolicy.OnSuccess, Ct)).Value);
        }

        client.DefaultRequestHeaders.Authorization = null;
        using var denied = await AccountJourney.PostAsync(client, "/api/auth/deletion/cancel", new { cancelTicket = secret }, Ct);
        Assert.Equal(expiredTicket ? HttpStatusCode.Forbidden : HttpStatusCode.Conflict, denied.StatusCode);
        Assert.Equal(ArquitecturaBaseMultitenant.Domain.Users.UserStatus.PendingDeletion,
            (await services.GetRequiredService<IUserRepository>().GetByIdAsync(account.UserId, Ct))!.Status);
        var hash = secrets.Hash(secret);
        Assert.Null((await services.GetRequiredService<ApplicationDbContext>().AccountDeletionCancelTickets.AsNoTracking()
            .SingleAsync(ticket => ticket.TokenHash == hash, Ct)).ConsumedAtUtc);
    }
}
