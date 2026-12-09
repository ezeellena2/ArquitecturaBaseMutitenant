using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

[Collection(ApiTestGroup.Name)]
public sealed class PlatformOutboxValidityTests
{
    private const string Path = "/api/platform/settings";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Saved_periods_govern_new_deadlines_and_an_old_client_preserves_them()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        using var client = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);

        using var settings = await ReadSettingsAsync(client);
        var version = settings.RootElement.GetProperty("version").GetUInt32();
        AssertPeriods(settings, 15, 24, 24, 24, 72);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var clock = services.GetRequiredService<TimeProvider>();
        var createdAtUtc = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds()).UtcDateTime;
        var startsAtUtc = createdAtUtc.AddHours(8);
        var originalMessage = await EnqueueScheduledAsync(services, createdAtUtc, startsAtUtc);

        using var saved = await SaveAsync(client, version, new
        {
            botAutoReplyMinutes = 7,
            chatAndTemplatesHours = 36,
            broadcastsHours = 2,
            accountNoticesAndAlertsHours = 3,
            mandatoryLegalNoticesHours = 144,
        });
        var savedVersion = await SavedVersion.ReadAsync(saved, Ct);
        using var updated = await ReadSettingsAsync(client);
        Assert.Equal(savedVersion, updated.RootElement.GetProperty("version").GetUInt32());
        AssertPeriods(updated, 7, 36, 2, 3, 144);

        var policy = services.GetRequiredService<IOutboxValidityPolicy>();
        var windowClosesAtUtc = createdAtUtc.AddHours(5);
        Assert.Equal(createdAtUtc.AddMinutes(7),
            await policy.ResolveDeadlineUtcAsync(OutboxValidityCategory.BotAutoReply, createdAtUtc, Ct));
        Assert.Equal(windowClosesAtUtc, await policy.ResolveDeadlineUtcAsync(
            OutboxValidityCategory.ChatAndTemplates, createdAtUtc, Ct, capAtUtc: windowClosesAtUtc));
        Assert.Equal(createdAtUtc.AddHours(36), await policy.ResolveDeadlineUtcAsync(
            OutboxValidityCategory.ChatAndTemplates, createdAtUtc, Ct));
        Assert.Equal(startsAtUtc.AddHours(2), await policy.ResolveDeadlineUtcAsync(
            OutboxValidityCategory.Broadcasts, createdAtUtc, Ct, notBeforeUtc: startsAtUtc));
        Assert.Equal(createdAtUtc.AddHours(3), await policy.ResolveDeadlineUtcAsync(
            OutboxValidityCategory.AccountNoticesAndAlerts, createdAtUtc, Ct));
        Assert.Equal(createdAtUtc.AddHours(144), await policy.ResolveDeadlineUtcAsync(
            OutboxValidityCategory.MandatoryLegalNotices, createdAtUtc, Ct));
        var newMessage = await EnqueueScheduledAsync(services, createdAtUtc, startsAtUtc);

        using var stale = await SaveAsync(client, version, new
        {
            botAutoReplyMinutes = 8,
            chatAndTemplatesHours = 24,
            broadcastsHours = 24,
            accountNoticesAndAlertsHours = 24,
            mandatoryLegalNoticesHours = 72,
        });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var conflict = JsonDocument.Parse(await stale.Content.ReadAsStringAsync(Ct));
        Assert.Equal("General.ConcurrencyConflict", conflict.RootElement.GetProperty("code").GetString());

        var context = services.GetRequiredService<ApplicationDbContext>();
        var deadlines = await context.OutboxMessages.AsNoTracking()
            .Where(row => row.Id == originalMessage || row.Id == newMessage)
            .ToDictionaryAsync(row => row.Id, row => row.DiscardAfterUtc, Ct);
        Assert.Equal(startsAtUtc.AddHours(24), deadlines[originalMessage]);
        Assert.Equal(startsAtUtc.AddHours(2), deadlines[newMessage]);
        var securityEvent = await context.SecurityEvents.AsNoTracking().SingleAsync(
            row => row.ActorId == account.UserId && row.Type == SecurityEventType.PlatformSettingsChanged, Ct);
        using var changes = JsonDocument.Parse(securityEvent.Changes);
        AssertChange(changes, "botAutoReplyMinutes", 15, 7);
        AssertChange(changes, "chatAndTemplatesHours", 24, 36);
        AssertChange(changes, "broadcastsHours", 24, 2);
        AssertChange(changes, "accountNoticesAndAlertsHours", 24, 3);
        AssertChange(changes, "mandatoryLegalNoticesHours", 72, 144);
        using var auditResponse = await client.GetAsync($"/api/platform/audit/{securityEvent.Id:D}", Ct);
        Assert.Equal(HttpStatusCode.OK, auditResponse.StatusCode);
        using var audit = JsonDocument.Parse(await auditResponse.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Actualizar las vigencias del outbox", audit.RootElement.GetProperty("reason").GetString());

        using var oldClient = await SaveAsync(client, savedVersion);
        await SavedVersion.ReadAsync(oldClient, Ct);
        using var preserved = await ReadSettingsAsync(client);
        AssertPeriods(preserved, 7, 36, 2, 3, 144);
    }

    [Fact]
    public async Task Bounds_and_missing_values_use_the_nested_fields_and_only_a_manager_with_recent_proof_can_write()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        using var manager = Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, manager, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, [PlatformPermissions.Settings.Manage], Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);
        using var settings = await ReadSettingsAsync(manager);
        var version = settings.RootElement.GetProperty("version").GetUInt32();

        using var invalid = await SaveAsync(manager, version, new
        {
            botAutoReplyMinutes = 0,
            chatAndTemplatesHours = 73,
            broadcastsHours = 0,
            accountNoticesAndAlertsHours = 73,
            mandatoryLegalNoticesHours = 23,
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var problem = JsonDocument.Parse(await invalid.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Validation.Failed", problem.RootElement.GetProperty("code").GetString());
        var errors = problem.RootElement.GetProperty("errors");
        Assert.Equal(5, errors.EnumerateObject().Count());
        foreach (var field in new[] { "botAutoReplyMinutes", "chatAndTemplatesHours", "broadcastsHours",
            "accountNoticesAndAlertsHours", "mandatoryLegalNoticesHours" })
            Assert.NotEmpty(errors.GetProperty("outboxValidity." + field).EnumerateArray());

        using var missing = await SaveAsync(manager, version, new
        {
            botAutoReplyMinutes = 1,
            chatAndTemplatesHours = 72,
            broadcastsHours = 1,
            accountNoticesAndAlertsHours = 72,
        });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var required = JsonDocument.Parse(await missing.Content.ReadAsStringAsync(Ct));
        Assert.NotEmpty(required.RootElement.GetProperty("errors")
            .GetProperty("outboxValidity.mandatoryLegalNoticesHours").EnumerateArray());

        var valid = new
        {
            botAutoReplyMinutes = 60,
            chatAndTemplatesHours = 1,
            broadcastsHours = 72,
            accountNoticesAndAlertsHours = 1,
            mandatoryLegalNoticesHours = 168,
        };
        using var reader = Client(factory);
        var readOnlyAccount = await AccountJourney.RegisterAsync(factory, reader, Ct);
        await PlatformOperators.GrantAsync(factory.Services, readOnlyAccount.UserId, [PlatformPermissions.Settings.Read], Ct);
        await AccountJourney.AuthorizeAsync(reader, "platform", Ct);
        using var readOnly = await ReadSettingsAsync(reader);
        AssertPeriods(readOnly, 15, 24, 24, 24, 72);
        using var denied = await SaveAsync(reader, version, valid);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var expiredAtUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-1);
        await context.PlatformSessions.Where(session => session.UserId == account.UserId).ExecuteUpdateAsync(
            setters => setters.SetProperty(session => session.RecentProofUntilUtc, expiredAtUtc), Ct);
        using var challenge = await SaveAsync(manager, version, valid);
        Assert.Equal(HttpStatusCode.Forbidden, challenge.StatusCode);
        using var challengeJson = JsonDocument.Parse(await challenge.Content.ReadAsStringAsync(Ct));
        Assert.Equal(PlatformReauthenticationErrors.RequiredCode, challengeJson.RootElement.GetProperty("code").GetString());
        Assert.False(await context.SecurityEvents.AnyAsync(row => row.Type == SecurityEventType.PlatformSettingsChanged
            && (row.ActorId == account.UserId || row.ActorId == readOnlyAccount.UserId), Ct));
        using var unchanged = await ReadSettingsAsync(manager);
        Assert.Equal(version, unchanged.RootElement.GetProperty("version").GetUInt32());
    }

    private static async Task<Guid> EnqueueScheduledAsync(IServiceProvider services, DateTime createdAtUtc, DateTime startsAtUtc)
    {
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync<Result<Guid>>(async ct =>
        {
            var policy = services.GetRequiredService<IOutboxValidityPolicy>();
            var deadlineUtc = await policy.ResolveDeadlineUtcAsync(
                OutboxValidityCategory.Broadcasts, createdAtUtc, ct, notBeforeUtc: startsAtUtc);
            return services.GetRequiredService<IOutbox>().Enqueue(OutboxChannel.Email, "{}",
                options: new OutboxEnqueueOptions(DiscardAfterUtc: deadlineUtc, NotBeforeUtc: startsAtUtc));
        }, CommitPolicy.OnSuccess, Ct);
        return result.Value;
    }

    private static HttpClient Client(ApiFactory factory) =>
        factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<JsonDocument> ReadSettingsAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
    }

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, uint version, object? outboxValidity = null)
    {
        var values = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["consumerSignup"] = "Open",
            ["businessSignup"] = "RequiresApproval",
            ["maxOwnedOrganizations"] = 3,
            ["salesEmail"] = "ventas@example.com",
            ["supportEmail"] = "soporte@example.com",
            ["version"] = version,
            ["reason"] = "Actualizar las vigencias del outbox",
        };
        if (outboxValidity is not null) values.Add("outboxValidity", outboxValidity);
        return client.PutAsJsonAsync(Path, values, Ct);
    }

    private static void AssertPeriods(JsonDocument document, int bot, int chat, int broadcasts, int account, int legal)
    {
        var value = document.RootElement.GetProperty("outboxValidity");
        Assert.Equal(bot, value.GetProperty("botAutoReplyMinutes").GetInt32());
        Assert.Equal(chat, value.GetProperty("chatAndTemplatesHours").GetInt32());
        Assert.Equal(broadcasts, value.GetProperty("broadcastsHours").GetInt32());
        Assert.Equal(account, value.GetProperty("accountNoticesAndAlertsHours").GetInt32());
        Assert.Equal(legal, value.GetProperty("mandatoryLegalNoticesHours").GetInt32());
    }

    private static void AssertChange(JsonDocument changes, string field, int before, int after)
    {
        var change = changes.RootElement.GetProperty("outboxValidity." + field);
        Assert.Equal(before, change.GetProperty("before").GetInt32());
        Assert.Equal(after, change.GetProperty("after").GetInt32());
    }
}
