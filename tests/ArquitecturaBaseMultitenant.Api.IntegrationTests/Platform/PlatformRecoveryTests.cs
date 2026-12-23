using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>
/// Plataforma › Recuperaciones: el operador con <c>platform.recoveries.manage</c> revisa los pedidos, aprueba (el
/// correo nuevo pasa a ser el principal, sin emitir sesión) o rechaza, siempre con motivo y versión.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class PlatformRecoveryTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, AccountRecoveryStatus.Approved)]
    [InlineData(false, AccountRecoveryStatus.Rejected)]
    public async Task A_deferred_account_notice_preserves_the_read_version_for_the_human_decision(
        bool approve, AccountRecoveryStatus expectedStatus)
    {
        await using var manualQueueHost = WithManualQueue();
        using var person = Client();
        var account = await AccountJourney.RegisterAsync(factory, person, Ct);
        using var platform = await OperatorAsync([PlatformPermissions.Recoveries.Manage]);
        using var anonymous = manualQueueHost.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var newEmail = $"aviso-diferido-{Guid.NewGuid():N}@example.test";
        await RecoveryJourney.SubmitAsync(factory, anonymous, newEmail, account.Email.Value, Ct);
        var rowBeforeNotice = await RowAsync(platform, newEmail);
        var id = rowBeforeNotice.GetProperty("id").GetGuid();
        var readVersion = rowBeforeNotice.GetProperty("version").GetUInt32();

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var beforeNotice = await db.AccountRecoveryRequests.AsNoTracking().SingleAsync(item => item.Id == id, Ct);
        Assert.Equal(AccountRecoveryStatus.Pending, beforeNotice.Status);
        Assert.Equal(readVersion, beforeNotice.Version);
        Assert.False(await db.AccountRecoveryNotices.AnyAsync(item => item.Id == id, Ct));

        // No cambia otro operador: corre el consumidor del aviso después de que el operador leyó la versión.
        Assert.True((await services.GetRequiredService<IQueuedMessageConsumer<NotifyAccountRecovery>>()
            .ConsumeAsync(new NotifyAccountRecovery(null), Ct)).IsSuccess);
        var afterNotice = await db.AccountRecoveryRequests.AsNoTracking().SingleAsync(item => item.Id == id, Ct);
        Assert.True(await db.AccountRecoveryNotices.AnyAsync(item => item.Id == id, Ct));
        Assert.Equal(readVersion, afterNotice.Version);
        Assert.Equal(AccountRecoveryStatus.Pending, afterNotice.Status);
        var methodsBeforeDecision = await db.LoginMethods.AsNoTracking().Where(method => method.UserId == account.UserId)
            .OrderBy(method => method.Id)
            .Select(method => new { method.Id, method.Type, method.Value, method.IsPrimary, method.VerifiedAtUtc })
            .ToArrayAsync(Ct);
        var eventsBeforeDecision = await db.SecurityEvents.AsNoTracking().OrderBy(item => item.Id)
            .Select(item => item.Id).ToArrayAsync(Ct);
        var outboxBeforeDecision = await OutboxIdsAsync();
        var action = approve ? "approve" : "reject";
        const string reason = "Prueba dirigida de versión.";

        using var resolved = await PlatformJourney.PostAsync(platform, $"/api/platform/recoveries/{id:D}/{action}",
            new { version = readVersion, reason }, Ct);
        var savedVersion = await SavedVersion.ReadAsync(resolved, Ct);
        Assert.False(resolved.Headers.Contains("Set-Cookie"));
        var decided = await db.AccountRecoveryRequests.AsNoTracking().SingleAsync(item => item.Id == id, Ct);
        Assert.Equal(expectedStatus, decided.Status);
        Assert.Equal(savedVersion, decided.Version);
        Assert.Equal(savedVersion, (await RowAsync(platform, newEmail)).GetProperty("version").GetUInt32());
        Assert.NotEqual(afterNotice.Version, savedVersion);
        Assert.NotNull(decided.DecidedAtUtc);
        Assert.Equal(reason, decided.DecisionReason);
        var eventType = approve ? SecurityEventType.AccountRecoveryApproved : SecurityEventType.AccountRecoveryRejected;
        Assert.Single(await db.SecurityEvents.AsNoTracking()
            .Where(item => !eventsBeforeDecision.Contains(item.Id) && item.Type == eventType
                && item.TargetAccountId == account.UserId).ToArrayAsync(Ct));
        var notice = Assert.Single(await EmailsAsync(services, newEmail, outboxBeforeDecision));
        Assert.Equal(approve ? "Recuperaste tu cuenta" : "No pudimos recuperar tu cuenta", notice.Subject);
        Assert.Equal(approve, await db.LoginMethods.AsNoTracking()
            .AnyAsync(method => method.UserId == account.UserId && method.Value == newEmail && method.IsPrimary, Ct));
        Assert.Equal(methodsBeforeDecision.Length + (approve ? 1 : 0),
            await db.LoginMethods.CountAsync(method => method.UserId == account.UserId, Ct));
    }

    [Fact]
    public async Task A_request_warning_consumed_after_approval_reaches_only_the_previous_contacts_once()
    {
        await using var manualQueueHost = WithManualQueue();
        using var person = Client();
        var account = await AccountJourney.RegisterAsync(factory, person, Ct);
        using var platform = await OperatorAsync([PlatformPermissions.Recoveries.Manage]);
        using var anonymous = manualQueueHost.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var newEmail = $"aviso-posterior-{Guid.NewGuid():N}@example.test";
        await RecoveryJourney.SubmitAsync(factory, anonymous, newEmail, account.Email.Value, Ct);
        var row = await RowAsync(platform, newEmail);
        var id = row.GetProperty("id").GetGuid();
        var before = await OutboxIdsAsync();
        using var approved = await PlatformJourney.PostAsync(platform, $"/api/platform/recoveries/{id:D}/approve",
            new { version = row.GetProperty("version").GetUInt32(), reason = "Solicitud confirmada." }, Ct);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.AccountRecoveryNotices.AnyAsync(notice => notice.Id == id, Ct));
        var consumer = services.GetRequiredService<IQueuedMessageConsumer<NotifyAccountRecovery>>();
        Assert.True((await consumer.ConsumeAsync(new NotifyAccountRecovery(null), Ct)).IsSuccess);
        Assert.True(await db.AccountRecoveryNotices.AnyAsync(notice => notice.Id == id, Ct));
        Assert.True((await consumer.ConsumeAsync(new NotifyAccountRecovery(null), Ct)).IsSuccess);

        var current = await EmailsAsync(services, newEmail, before);
        Assert.Equal(["Recuperaste tu cuenta"], current.Select(message => message.Subject));
        var previous = await EmailsAsync(services, account.Email.Value, before);
        Assert.Equal(["Agregaste un correo a tu cuenta", "Alguien pidió recuperar tu cuenta"],
            previous.Select(message => message.Subject).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("approve", "approve")]
    [InlineData("approve", "reject")]
    [InlineData("reject", "reject")]
    public async Task Two_human_decisions_with_the_same_version_have_one_effect_and_the_terminal_notice_preserves_it(
        string firstAction, string secondAction)
    {
        using var person = Client();
        var account = await AccountJourney.RegisterAsync(factory, person, Ct);
        using var firstOperator = await OperatorAsync([PlatformPermissions.Recoveries.Manage]);
        using var secondOperator = await OperatorAsync([PlatformPermissions.Recoveries.Manage]);
        using var anonymous = Client();
        var newEmail = $"decision-simultanea-{Guid.NewGuid():N}@example.test";
        await RecoveryJourney.SubmitAsync(factory, anonymous, newEmail, account.Email.Value, Ct);
        var row = await RowAsync(firstOperator, newEmail);
        var id = row.GetProperty("id").GetGuid();
        var version = row.GetProperty("version").GetUInt32();

        var before = await OutboxIdsAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var methodsBefore = await db.LoginMethods.CountAsync(method => method.UserId == account.UserId, Ct);

        var responses = await Task.WhenAll(
            PlatformJourney.PostAsync(firstOperator, $"/api/platform/recoveries/{id:D}/{firstAction}",
                new { version, reason = "Primera decisión" }, Ct),
            PlatformJourney.PostAsync(secondOperator, $"/api/platform/recoveries/{id:D}/{secondAction}",
                new { version, reason = "Segunda decisión" }, Ct));
        using var first = responses[0];
        using var second = responses[1];
        var winner = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("General.ConcurrencyConflict", await CodeAsync(loser));
        var savedVersion = await SavedVersion.ReadAsync(winner, Ct);
        var decided = await db.AccountRecoveryRequests.AsNoTracking().SingleAsync(item => item.Id == id, Ct);
        Assert.Equal(savedVersion, decided.Version);
        var approved = decided.Status == AccountRecoveryStatus.Approved;
        Assert.Equal(approved ? AccountRecoveryStatus.Approved : AccountRecoveryStatus.Rejected, decided.Status);
        Assert.Single(await db.SecurityEvents.AsNoTracking().Where(item => item.TargetAccountId == account.UserId
            && (item.Type == SecurityEventType.AccountRecoveryApproved || item.Type == SecurityEventType.AccountRecoveryRejected))
            .ToArrayAsync(Ct));
        Assert.Equal(methodsBefore + (approved ? 1 : 0),
            await db.LoginMethods.CountAsync(method => method.UserId == account.UserId, Ct));
        var decisionNotice = Assert.Single(await EmailsAsync(scope.ServiceProvider, newEmail, before));
        Assert.Equal(approved ? "Recuperaste tu cuenta" : "No pudimos recuperar tu cuenta", decisionNotice.Subject);

        await using (var safetyScope = factory.Services.CreateAsyncScope())
        {
            await safetyScope.ServiceProvider.GetRequiredService<StartupRecoveryCoordinator>().ExecuteAsync(startedAtUtc: null, Ct);
        }
        var afterNotice = await RowAsync(firstOperator, newEmail);
        Assert.Equal(savedVersion, afterNotice.GetProperty("version").GetUInt32());
        Assert.True(await db.AccountRecoveryNotices.AnyAsync(notice => notice.Id == id, Ct));
        using var repeated = await PlatformJourney.PostAsync(firstOperator, $"/api/platform/recoveries/{id:D}/reject",
            new { version = savedVersion, reason = "Ya decidida" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        Assert.Equal(AccountRecoveryErrors.AlreadyResolvedCode, await CodeAsync(repeated));
    }

    [Fact]
    public async Task Approving_makes_the_new_email_the_primary_method_and_the_person_enters_with_it()
    {
        using var person = Client();
        var account = await AccountJourney.RegisterAsync(factory, person, Ct);
        await RecoveryJourney.AgeCodesAsync(factory, account.Email.Value, Ct);
        var newEmail = $"recupera-{Guid.NewGuid():N}@example.test";
        var accountOutbox = await OutboxIdsAsync();
        using var anonymous = Client();
        await RecoveryJourney.SubmitAsync(factory, anonymous, newEmail, account.Email.Value, Ct);
        // El aviso a la cuenta sale al momento por RabbitMQ.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            for (var attempt = 0; attempt < 200 && (await EmailsAsync(scope.ServiceProvider, account.Email.Value, accountOutbox)).Length == 0; attempt++)
            {
                await Task.Delay(25, Ct);
            }

            // A la cuenta le avisan por sus métodos; a quien hizo el pedido, nada que la delate.
            var warning = Assert.Single(await EmailsAsync(scope.ServiceProvider, account.Email.Value, accountOutbox));
            Assert.Equal("Alguien pidió recuperar tu cuenta", warning.Subject);
        }

        using var platform = await OperatorAsync([PlatformPermissions.Recoveries.Manage]);
        var row = await RowAsync(platform, newEmail);
        Assert.Equal(account.UserId, row.GetProperty("accountId").GetGuid());
        Assert.Equal("Pending", row.GetProperty("status").GetString());
        Assert.Equal("Email", row.GetProperty("previousMethodType").GetString());
        Assert.Equal(account.Email.Value[..2] + "•••@example.test", row.GetProperty("previousMethod").GetString());
        Assert.Equal("re•••@example.test", row.GetProperty("newMethod").GetString());
        var counts = await GetAsync(platform, "filter-counts?search=" + Uri.EscapeDataString(newEmail));
        Assert.Equal(1, counts.GetProperty("total").GetInt32());
        Assert.Equal(1, counts.GetProperty("statuses").EnumerateArray()
            .Single(item => item.GetProperty("status").GetString() == "Pending").GetProperty("count").GetInt32());
        var id = row.GetProperty("id").GetGuid();

        using var withoutReason = await PlatformJourney.PostAsync(platform, $"/api/platform/recoveries/{id:D}/approve",
            new { version = row.GetProperty("version").GetUInt32(), reason = " " }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, withoutReason.StatusCode);
        var newOutbox = await OutboxIdsAsync();
        using var approved = await PlatformJourney.PostAsync(platform, $"/api/platform/recoveries/{id:D}/approve",
            new { version = row.GetProperty("version").GetUInt32(), reason = "Confirmó sus datos por videollamada." }, Ct);
        var approvedVersion = await SavedVersion.ReadAsync(approved, Ct);
        Assert.NotEqual(row.GetProperty("version").GetUInt32(), approvedVersion);
        Assert.False(approved.Headers.Contains("Set-Cookie"));
        var resolved = await RowAsync(platform, newEmail);
        Assert.Equal("Approved", resolved.GetProperty("status").GetString());
        Assert.Equal(approvedVersion, resolved.GetProperty("version").GetUInt32());
        Assert.Equal("Confirmó sus datos por videollamada.", resolved.GetProperty("reason").GetString());
        Assert.NotEqual(JsonValueKind.Null, resolved.GetProperty("decidedAtUtc").ValueKind);
        using var again = await PlatformJourney.PostAsync(platform, $"/api/platform/recoveries/{id:D}/approve",
            new { version = approvedVersion, reason = "Otra vez" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(AccountRecoveryErrors.AlreadyResolvedCode, await CodeAsync(again));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<ApplicationDbContext>();
            var methods = await db.LoginMethods.AsNoTracking().Where(method => method.UserId == account.UserId).ToArrayAsync(Ct);
            var added = Assert.Single(methods, method => method.Value == newEmail);
            Assert.NotNull(added.VerifiedAtUtc);
            Assert.True(added.IsPrimary);
            Assert.Single(methods, method => method.IsPrimary);
            var ev = await db.SecurityEvents.AsNoTracking()
                .SingleAsync(item => item.Type == SecurityEventType.AccountRecoveryApproved && item.TargetAccountId == account.UserId, Ct);
            Assert.Equal(AuditActorKind.PlatformOperator, ev.ActorKind);
            Assert.Equal("Confirmó sus datos por videollamada.", ev.Reason);
            Assert.DoesNotContain(newEmail, ev.Changes);
            // Al correo nuevo le llega un solo aviso, «Recuperaste tu cuenta».
            var notice = Assert.Single(await EmailsAsync(services, newEmail, newOutbox));
            Assert.Equal("Recuperaste tu cuenta", notice.Subject);
            Assert.Contains("https://localhost:5174/login", notice.TextBody, StringComparison.Ordinal);
            Assert.DoesNotContain("videollamada", notice.TextBody);
            // ADR 0033: como cualquier método nuevo, el correo sumado se avisa en los demás métodos de la cuenta.
            var methodNotice = Assert.Single(await EmailsAsync(services, account.Email.Value, newOutbox));
            Assert.Equal("Agregaste un correo a tu cuenta", methodNotice.Subject);
            Assert.Contains("https://localhost:5174/cuenta", methodNotice.TextBody, StringComparison.Ordinal);
            Assert.True(await db.SecurityEvents.AsNoTracking().AnyAsync(item =>
                item.Type == SecurityEventType.LoginMethodChanged && item.TargetAccountId == account.UserId, Ct));
        }

        // Con el correo nuevo ya puede entrar.
        await RecoveryJourney.AgeCodesAsync(factory, newEmail, Ct);
        using var login = await AccountJourney.PostAsync(anonymous, "/api/auth/login-code", new { email = newEmail }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);
        var code = await PickupCodeReader.ReadAsync(factory.Services, newEmail, Ct);
        using var verified = await AccountJourney.PostAsync(anonymous, "/api/auth/login-code/verify",
            new { email = newEmail, code, returnUrl = "/invitacion" }, Ct);
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
    }

    [Fact]
    public async Task A_legacy_request_without_an_account_can_only_be_rejected()
    {
        using var anonymous = Client();
        var newEmail = $"sin-cuenta-{Guid.NewGuid():N}@example.test";
        // Los pedidos previos a ADR 0043 siguen en la bandeja, aunque el Submit actual rechace un correo sin cuenta.
        var nonce = new string('C', 43);
        using var requested = await AccountJourney.PostAsync(anonymous, "/api/account-recovery/code", new { email = newEmail, nonce }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await PickupCodeReader.ReadAsync(factory.Services, newEmail, Ct);
        using var verified = await AccountJourney.PostAsync(anonymous, "/api/account-recovery/verify", new { email = newEmail, nonce, code }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        await using (var setup = factory.Services.CreateAsyncScope())
        {
            var setupServices = setup.ServiceProvider;
            await setupServices.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var setupDb = setupServices.GetRequiredService<ApplicationDbContext>();
                var loginCode = await setupDb.LoginCodes.SingleAsync(item => item.Destination == newEmail && item.Purpose == LoginCodePurpose.AccountRecovery, ct);
                setupServices.GetRequiredService<IAccountRecoveryRepository>().Add(AccountRecoveryRequest.Submit(loginCode.Id,
                    LoginMethodType.Email, $"nadie-{Guid.NewGuid():N}@example.test", Email.Create(newEmail).Value, null,
                    setupServices.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        using var platform = await OperatorAsync([PlatformPermissions.Recoveries.Manage]);
        var row = await RowAsync(platform, newEmail);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("accountId").ValueKind);
        var id = row.GetProperty("id").GetGuid();
        var version = row.GetProperty("version").GetUInt32();

        var beforeAccountNotice = await OutboxIdsAsync();
        await using (var safetyScope = factory.Services.CreateAsyncScope())
        {
            await safetyScope.ServiceProvider.GetRequiredService<StartupRecoveryCoordinator>().ExecuteAsync(startedAtUtc: null, Ct);
        }
        Assert.Equal(version, (await RowAsync(platform, newEmail)).GetProperty("version").GetUInt32());
        await using (var noticeScope = factory.Services.CreateAsyncScope())
        {
            var noticeServices = noticeScope.ServiceProvider;
            Assert.True(await noticeServices.GetRequiredService<ApplicationDbContext>().AccountRecoveryNotices
                .AnyAsync(notice => notice.Id == id, Ct));
            Assert.Empty(await EmailsAsync(noticeServices, newEmail, beforeAccountNotice));
        }

        using var approved = await PlatformJourney.PostAsync(platform, $"/api/platform/recoveries/{id:D}/approve",
            new { version, reason = "Parece suya" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);
        Assert.Equal(AccountRecoveryErrors.NoAccountCode, await CodeAsync(approved));
        var outbox = await OutboxIdsAsync();
        using var rejected = await PlatformJourney.PostAsync(platform, $"/api/platform/recoveries/{id:D}/reject",
            new { version, reason = "No hay ninguna cuenta con el método de antes." }, Ct);
        var rejectedVersion = await SavedVersion.ReadAsync(rejected, Ct);
        Assert.NotEqual(version, rejectedVersion);
        var resolved = await RowAsync(platform, newEmail);
        Assert.Equal("Rejected", resolved.GetProperty("status").GetString());
        Assert.Equal(rejectedVersion, resolved.GetProperty("version").GetUInt32());
        using var again = await PlatformJourney.PostAsync(platform, $"/api/platform/recoveries/{id:D}/reject",
            new { version = rejectedVersion, reason = "Otra vez" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(AccountRecoveryErrors.AlreadyResolvedCode, await CodeAsync(again));

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var ev = await db.SecurityEvents.AsNoTracking().OrderByDescending(item => item.OccurredAtUtc)
            .FirstAsync(item => item.Type == SecurityEventType.AccountRecoveryRejected
                && item.Reason == "No hay ninguna cuenta con el método de antes.", Ct);
        Assert.Null(ev.TargetAccountId);
        Assert.False(await db.LoginMethods.AnyAsync(method => method.Value == newEmail, Ct));
        var notice = Assert.Single(await EmailsAsync(services, newEmail, outbox));
        Assert.Equal("No pudimos recuperar tu cuenta", notice.Subject);
    }

    [Fact]
    public async Task Approval_stops_when_the_new_email_now_has_an_account_and_only_recovery_managers_review()
    {
        using var person = Client();
        var account = await AccountJourney.RegisterAsync(factory, person, Ct);
        var newEmail = $"ocupado-{Guid.NewGuid():N}@example.test";
        using var anonymous = Client();
        await RecoveryJourney.SubmitAsync(factory, anonymous, newEmail, account.Email.Value, Ct);
        await RecoveryJourney.AgeCodesAsync(factory, newEmail, Ct);
        using var other = Client();
        await AccountJourney.RegisterAsync(factory, other, Ct, ArquitecturaBaseMultitenant.Domain.ValueObjects.Email.Create(newEmail).Value);

        using var platform = await OperatorAsync([PlatformPermissions.Recoveries.Manage]);
        var row = await RowAsync(platform, newEmail);
        using var approved = await PlatformJourney.PostAsync(platform,
            $"/api/platform/recoveries/{row.GetProperty("id").GetGuid():D}/approve",
            new { version = row.GetProperty("version").GetUInt32(), reason = "Parece suya" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);
        Assert.Equal(AccountRecoveryErrors.MethodInUseCode, await CodeAsync(approved));

        using var noSession = Client();
        using var unauthenticated = await noSession.GetAsync("/api/platform/recoveries/paged", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using var consumer = await person.GetAsync("/api/platform/recoveries/paged", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, consumer.StatusCode);
        using var reader = await OperatorAsync([PlatformPermissions.Accounts.Read]);
        using var forbidden = await reader.GetAsync("/api/platform/recoveries/paged", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task A_recovery_for_an_operator_account_cannot_be_approved()
    {
        // Si no, quien solo revisa recuperaciones podría darse la cuenta de un operador con más permisos.
        using var target = await OperatorAsync([PlatformPermissions.Operators.Manage]);
        var targetEmail = await EmailOfAsync(target);
        var newEmail = $"toma-{Guid.NewGuid():N}@example.test";
        using var anonymous = Client();
        await RecoveryJourney.SubmitAsync(factory, anonymous, newEmail, targetEmail, Ct);
        using var reviewer = await OperatorAsync([PlatformPermissions.Recoveries.Manage]);
        var row = await RowAsync(reviewer, newEmail);
        var id = row.GetProperty("id").GetGuid();

        using var approved = await PlatformJourney.PostAsync(reviewer, $"/api/platform/recoveries/{id:D}/approve",
            new { version = row.GetProperty("version").GetUInt32(), reason = "Parece suya" }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);
        Assert.Equal(AccountRecoveryErrors.OperatorAccountCode, await CodeAsync(approved));
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().LoginMethods
            .AnyAsync(method => method.Value == newEmail, Ct));
    }

    private static async Task<string> EmailOfAsync(HttpClient client)
    {
        using var me = await client.GetAsync("/api/me", Ct);
        Assert.True(me.StatusCode == HttpStatusCode.OK, await me.Content.ReadAsStringAsync(Ct));
        return JsonDocument.Parse(await me.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("email").GetString()!;
    }

    private HttpClient Client() =>
        factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private async Task<HttpClient> OperatorAsync(IReadOnlyCollection<string> permissions)
    {
        var client = Client();
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, permissions, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return client;
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync("/api/platform/recoveries/" + path, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.Clone();
    }

    private static async Task<JsonElement> RowAsync(HttpClient client, string newEmail) =>
        Assert.Single((await GetAsync(client, "paged?search=" + Uri.EscapeDataString(newEmail)))
            .GetProperty("items").EnumerateArray().ToArray());

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return problem.RootElement.GetProperty("code").GetString();
    }

    private async Task<Guid[]> OutboxIdsAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Select(message => message.Id).ToArrayAsync(Ct);
    }

    private static async Task<EmailMessage[]> EmailsAsync(IServiceProvider services, string to, Guid[] before)
    {
        var protector = services.GetRequiredService<IPayloadProtector>();
        var payloads = await services.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(message => message.Channel == "email" && !before.Contains(message.Id) && message.EncryptedPayload.Length > 0)
            .Select(message => message.EncryptedPayload).ToArrayAsync(Ct);
        return payloads.Select(payload => JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(payload))!)
            .Where(message => string.Equals(message.To, to, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    private WebApplicationFactory<Program> WithManualQueue() =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(factory.Services.GetRequiredService<IDataProtectionProvider>());
            services.AddScoped<IMessageQueue, NoOpMessageQueue>();
        }));

    private sealed class NoOpMessageQueue : IMessageQueue
    {
        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage =>
            Task.CompletedTask;

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage =>
            Task.CompletedTask;
    }
}
