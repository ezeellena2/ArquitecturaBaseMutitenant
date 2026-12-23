using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// KAN-49: tope mensual global en USD para el espacio Personal (configuración en Plataforma, admisión entre usuarios,
/// privacidad B2C en State, avisos 80 % / 100 % a soporte y fila agregada «Personas» en Plataforma › Uso).
/// </summary>
public sealed class AssistantPersonalMonthlyBudgetTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTime NowUtc = new(2027, 2, 10, 12, 0, 0, DateTimeKind.Utc);
    private static Money Usd(decimal amount) => new(amount, CurrencyCode.Create("USD").Value);

    private static AssistantPriceSnapshot Price(decimal perMillion = .1m, decimal outputPerMillion = .5m) =>
        AssistantPriceSnapshot.Create(Guid.CreateVersion7(), "fixture-personal", "v1",
            Usd(perMillion), Usd(outputPerMillion), Usd(perMillion), Usd(perMillion), Usd(perMillion),
            null, null, null, null, null, null);

    [Fact]
    public async Task Platform_settings_roundtrips_monthly_personal_budget_and_validates_bounds()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        using var operatorClient = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, operatorClient, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(operatorClient, "platform", Ct);

        using var initial = await operatorClient.GetFromJsonAsync<JsonDocument>("/api/platform/assistant/settings", Ct);
        Assert.Equal(AssistantFeature.DefaultMonthlyPersonalBudget,
            initial!.RootElement.GetProperty("monthlyPersonalBudget").GetProperty("amount").GetDecimal());
        Assert.Equal("USD", initial.RootElement.GetProperty("monthlyPersonalBudget").GetProperty("currency").GetString());

        var modelId = initial.RootElement.GetProperty("defaultModelId").GetGuid();
        var allowed = initial.RootElement.GetProperty("allowedModelIds").EnumerateArray().Select(v => v.GetGuid()).ToArray();
        var version = initial.RootElement.GetProperty("version").GetUInt32();

        using var invalidCurrency = await operatorClient.PutAsJsonAsync("/api/platform/assistant/settings", new
        {
            defaultModelId = modelId,
            allowedModelIds = allowed,
            effort = "low",
            dailyMessageLimit = 50,
            monthlyOrganizationBudget = new { amount = 100m, currency = "USD" },
            monthlyPersonalBudget = new { amount = 50m, currency = "ARS" },
            personalEnabled = true,
            retentionDays = 30,
            keyAction = "keep",
            version,
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalidCurrency.StatusCode);

        using var updated = await operatorClient.PutAsJsonAsync("/api/platform/assistant/settings", new
        {
            defaultModelId = modelId,
            allowedModelIds = allowed,
            effort = "low",
            dailyMessageLimit = 50,
            monthlyOrganizationBudget = new { amount = 100m, currency = "USD" },
            monthlyPersonalBudget = new { amount = 75m, currency = "USD" },
            personalEnabled = true,
            retentionDays = 30,
            keyAction = "keep",
            version,
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        using var reread = await operatorClient.GetFromJsonAsync<JsonDocument>("/api/platform/assistant/settings", Ct);
        Assert.Equal(75m, reread!.RootElement.GetProperty("monthlyPersonalBudget").GetProperty("amount").GetDecimal());
        Assert.Equal("USD", reread.RootElement.GetProperty("monthlyPersonalBudget").GetProperty("currency").GetString());
        Assert.True(reread.RootElement.GetProperty("personalEnabled").GetBoolean());
    }

    [Fact]
    public async Task Personal_global_monthly_budget_blocks_across_users_keeps_b2c_privacy_enqueues_alerts_and_shows_usage_row()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();

        using var firstClient = AssistantTestData.Client(factory);
        var first = await AccountJourney.RegisterAsync(factory, firstClient, Ct);
        var firstPersonalId = await AssistantTestData.ActiveTenantAsync(firstClient);

        using var secondClient = AssistantTestData.Client(factory);
        var second = await AccountJourney.RegisterAsync(factory, secondClient, Ct);
        var secondPersonalId = await AssistantTestData.ActiveTenantAsync(secondClient);

        using var operatorClient = AssistantTestData.Client(factory);
        var operatorAccount = await AccountJourney.RegisterAsync(factory, operatorClient, Ct);
        await PlatformOperators.GrantAsync(factory.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(operatorClient, "platform", Ct);

        // Configure platform Personal budget to USD 10.00 and enable Personal assistant.
        using var initial = await operatorClient.GetFromJsonAsync<JsonDocument>("/api/platform/assistant/settings", Ct);
        var modelId = initial!.RootElement.GetProperty("defaultModelId").GetGuid();
        var allowed = initial.RootElement.GetProperty("allowedModelIds").EnumerateArray().Select(v => v.GetGuid()).ToArray();
        var version = initial.RootElement.GetProperty("version").GetUInt32();
        using (var save = await operatorClient.PutAsJsonAsync("/api/platform/assistant/settings", new
        {
            defaultModelId = modelId,
            allowedModelIds = allowed,
            effort = "low",
            dailyMessageLimit = 50,
            monthlyOrganizationBudget = new { amount = 100m, currency = "USD" },
            monthlyPersonalBudget = new { amount = 10m, currency = "USD" },
            personalEnabled = true,
            retentionDays = 30,
            keyAction = "keep",
            version,
        }, Ct))
            Assert.Equal(HttpStatusCode.OK, save.StatusCode);

        // Seed a valid DataProtection platform key so GET /api/me/assistant treats Personal as configured.
        using (var keyScope = factory.Services.CreateScope())
        {
            var services = keyScope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var settings = await db.Set<AssistantPlatformSettings>().SingleAsync(ct);
                var cipher = services.GetRequiredService<IDataProtectionProvider>()
                    .CreateProtector(AssistantKeyProtector.PlatformPurpose)
                    .Protect("isolated-personal-monthly-budget-key"u8.ToArray());
                settings.ReplaceKey(cipher, "test");
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForPlatformSettings(
                    AuditActorKind.System, Guid.Empty, "Personal monthly budget fixture key",
                    services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        using (var platDoc = await operatorClient.GetFromJsonAsync<JsonDocument>("/api/platform/settings", Ct))
        {
            var platSettings = platDoc!.RootElement;
            using var savePlat = await operatorClient.PutAsJsonAsync("/api/platform/settings", new
            {
                consumerSignup = platSettings.GetProperty("consumerSignup").GetString(),
                businessSignup = platSettings.GetProperty("businessSignup").GetString(),
                maxOwnedOrganizations = platSettings.GetProperty("maxOwnedOrganizations").GetInt32(),
                salesEmail = "ventas@example.test",
                supportEmail = "soporte.plataforma@example.test",
                version = platSettings.GetProperty("version").GetUInt32(),
                reason = "Correo de soporte para alertas de presupuesto Personal",
            }, Ct);
            Assert.Equal(HttpStatusCode.OK, savePlat.StatusCode);
        }

        var firstBinding = new AssistantFinancialBinding(first.UserId, Access.Consumer, firstPersonalId);
        var secondBinding = new AssistantFinancialBinding(second.UserId, Access.Consumer, secondPersonalId);
        var highPrice = Price(35m, 35m);
        var smallPrice = Price(5m, 5m);

        // La admisión, el cierre y el aviso tienen que observar el mismo mes abierto, incluso en la réplica.
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc));
        using var clockHost = WithClock(factory, clock);
        // First consumer commits 8.6688 USD (5 * 49536 * $35/1M) of USD 10.00 -> triggers 80% Personal alert once and succeeds.
        var admission1 = await ReserveAndCompleteAsync(clockHost, firstBinding, highPrice, budget: 10m, calls: 5, inputPerCall: 49_536, outputPerCall: 0);
        Assert.True(admission1.IsSuccess, admission1.Error.Code);

        // Only one turn fits in the USD 1.3312 left (5 * (51200 + 2048) * $5/1M). Two consumers admitted at once from two hosts
        // go through the global PersonalBudget advisory lock: exactly one is admitted and the other gets the Personal 429.
        clock.Advance(TimeSpan.FromMinutes(5));
        using var replica = WithClock(factory, clock);
        _ = replica.Services;
        var concurrent = await Task.WhenAll(
            ReserveAsync(clockHost, firstBinding, smallPrice, Guid.CreateVersion7(), budget: 10m),
            ReserveAsync(replica, secondBinding, smallPrice, Guid.CreateVersion7(), budget: 10m));
        var admitted = Assert.Single(concurrent, result => result.IsSuccess).Value;
        Assert.Equal(AssistantErrors.LimitPersonalMonthlyReachedCode, Assert.Single(concurrent, result => result.IsFailure).Error.Code);

        // The admitted turn commits that 1.3312 USD -> total 10.0000 USD >= 10.00 USD -> triggers 100% Personal alert.
        var completed = await CompleteAsync(clockHost, admitted.IsBoundTo(firstBinding) ? firstBinding : secondBinding, admitted.Id,
            calls: 5, inputPerCall: 51_200, outputPerCall: 2_048);
        Assert.True(completed.IsSuccess, completed.Error.Code);

        // Next reservation for any consumer user fails with LimitPersonalMonthlyReached until 2027-03-01T00:00:00Z.
        clock.Advance(TimeSpan.FromMinutes(5));
        var blocked = await ReserveAsync(clockHost, secondBinding, smallPrice, Guid.CreateVersion7(), budget: 10m);
        Assert.True(blocked.IsFailure);
        Assert.Equal(AssistantErrors.LimitPersonalMonthlyReachedCode, blocked.Error.Code);
        var expectedReset = new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(expectedReset, blocked.Error.Metadata!["monthlyResetAtUtc"]);

        // Verify unique Personal 80% & 100% alerts in outbox targeting support email linking /plataforma/asistente/uso.
        using (var read = factory.Services.CreateScope())
        {
            var db = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var alerts = await db.Set<AssistantBudgetAlert>().AsNoTracking()
                .Where(row => row.Scope == AssistantBudgetScope.Personal)
                .OrderBy(row => row.Threshold)
                .ToArrayAsync(Ct);
            Assert.Equal(2, alerts.Length);
            Assert.Equal([80, 100], alerts.Select(a => a.Threshold).ToArray());
            Assert.Equal(NowUtc, alerts[0].EnqueuedAtUtc);
            Assert.Equal(NowUtc.AddMinutes(5), alerts[1].EnqueuedAtUtc);

            var protector = read.ServiceProvider.GetRequiredService<IPayloadProtector>();
            foreach (var alert in alerts)
            {
                var delivery = await db.Set<AssistantBudgetDelivery>().AsNoTracking().SingleAsync(row => row.AlertId == alert.Id, Ct);
                Assert.Null(delivery.UserId);
                var message = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == delivery.MessageId, Ct);
                Assert.Equal("email", message.Channel);
                Assert.Null(message.UserId);
                Assert.Null(message.TenantId);
                Assert.Equal(alert.EnqueuedAtUtc, message.CreatedAtUtc);
                Assert.True(message.DiscardAfterUtc > message.CreatedAtUtc && message.DiscardAfterUtc <= expectedReset);
                var email = JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(message.EncryptedPayload))!;
                Assert.Equal("soporte.plataforma@example.test", email.To);
                Assert.Contains("Personas", email.Subject, StringComparison.Ordinal);
                Assert.Contains("/plataforma/asistente/uso", email.TextBody, StringComparison.Ordinal);
                Assert.DoesNotContain("organización", email.TextBody, StringComparison.OrdinalIgnoreCase);
            }
        }

        // Consumer GET /api/me/assistant pinned to February 2027 hides global USD numbers while exposing monthlyLimitReached and monthlyResetAtUtc.
        clock.Advance(TimeSpan.FromMinutes(5));
        using var consumerReadClient = TestClockCookies.Client(clockHost, new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await AccountJourney.RegisterAsync(clockHost, consumerReadClient, Ct);
        using var consumerState = await consumerReadClient.GetAsync("/api/me/assistant", Ct);
        Assert.Equal(HttpStatusCode.OK, consumerState.StatusCode);
        using var stateJson = await JsonDocument.ParseAsync(await consumerState.Content.ReadAsStreamAsync(Ct), cancellationToken: Ct);
        Assert.Equal(JsonValueKind.Null, stateJson.RootElement.GetProperty("monthlyBudget").ValueKind);
        Assert.Equal(JsonValueKind.Null, stateJson.RootElement.GetProperty("usedCost").ValueKind);
        Assert.Equal(JsonValueKind.Null, stateJson.RootElement.GetProperty("monthlyBudgetProgress").ValueKind);
        Assert.True(stateJson.RootElement.GetProperty("monthlyLimitReached").GetBoolean());
        Assert.Equal("2027-03-01T00:00:00Z", stateJson.RootElement.GetProperty("monthlyResetAtUtc").GetString());

        // Sending a new Consumer message over HTTP hits 429 Assistant.Limit.PersonalMonthlyReached with Retry-After + monthlyResetAtUtc.
        await AssistantExecutionActorTests.AcceptNoticeAsync(consumerReadClient, "/api/me/assistant/notice");
        using var createMsgConv = TestFeatures.AssistantTurns.AssistantTurnTestSession.Request(HttpMethod.Post, "/api/me/assistant/conversations", "{}", Guid.NewGuid());
        using var createdMsgConv = await consumerReadClient.SendAsync(createMsgConv, Ct);
        Assert.Equal(HttpStatusCode.Created, createdMsgConv.StatusCode);
        var convSummary = JsonSerializer.Deserialize<AssistantConversationSummaryResponse>(
            await createdMsgConv.Content.ReadAsStringAsync(Ct), TestFeatures.AssistantTurns.AssistantTurnTestSession.Json)!;
        using var blockedTurn = TestFeatures.AssistantTurns.AssistantTurnTestSession.Request(HttpMethod.Post,
            $"/api/me/assistant/conversations/{convSummary.Id:D}/messages",
            TestFeatures.AssistantTurns.AssistantTurnTestSession.Body(convSummary), Guid.NewGuid());
        using var limitedHttp = await consumerReadClient.SendAsync(blockedTurn, Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedHttp.StatusCode);
        Assert.NotNull(limitedHttp.Headers.RetryAfter?.Delta);
        using var problemJson = JsonDocument.Parse(await limitedHttp.Content.ReadAsStringAsync(Ct));
        Assert.Equal(AssistantErrors.LimitPersonalMonthlyReachedCode, problemJson.RootElement.GetProperty("code").GetString());
        Assert.Equal(expectedReset, problemJson.RootElement.GetProperty("monthlyResetAtUtc").GetDateTime());

        // Verify Plataforma › Uso returns the Personas aggregate row with MonthlyBudget=10.00 and BudgetProgress.
        using var usageDoc = await operatorClient.GetFromJsonAsync<JsonDocument>("/api/platform/assistant/usage?month=2027-02", Ct);
        var personalRow = Assert.Single(usageDoc!.RootElement.GetProperty("rows").GetProperty("items").EnumerateArray(),
            row => row.GetProperty("kind").GetString() == "personal");
        Assert.Equal(10m, personalRow.GetProperty("monthlyBudget").GetProperty("amount").GetDecimal());
        Assert.Equal("USD", personalRow.GetProperty("monthlyBudget").GetProperty("currency").GetString());
        Assert.Equal("LimitReached", personalRow.GetProperty("budgetProgress").GetProperty("status").GetString());
        Assert.True(personalRow.GetProperty("budgetProgress").GetProperty("fraction").GetDecimal() >= 1m);

        // Next UTC month succeeds cleanly.
        clock.SetUtcNow(new DateTimeOffset(expectedReset));
        var nextMonth = await ReserveAsync(clockHost, secondBinding, smallPrice, Guid.CreateVersion7(), budget: 10m);
        Assert.True(nextMonth.IsSuccess, nextMonth.Error.Code);
    }

    /// <summary>
    /// KAN-49 y ADR 0060: mientras conviven las dos versiones, la anterior anota las operaciones de Personas sin mes ni tope.
    /// La más nueva de esas no tapa en Plataforma › Uso el tope que trae la última operación que lo tiene.
    /// </summary>
    [Fact]
    public async Task A_personal_operation_without_budget_from_the_previous_version_does_not_hide_the_current_budget()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        using var consumerClient = AssistantTestData.Client(factory);
        var consumer = await AccountJourney.RegisterAsync(factory, consumerClient, Ct);
        var binding = new AssistantFinancialBinding(consumer.UserId, Access.Consumer, await AssistantTestData.ActiveTenantAsync(consumerClient));
        using var operatorClient = AssistantTestData.Client(factory);
        var operatorAccount = await AccountJourney.RegisterAsync(factory, operatorClient, Ct);
        await PlatformOperators.GrantAsync(factory.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(operatorClient, "platform", Ct);

        using var clockHost = WithClock(factory, new FakeTimeProvider(new DateTimeOffset(NowUtc)));
        var current = await ReserveAndCompleteAsync(clockHost, binding, Price(), budget: 10m, calls: 1, inputPerCall: 1_000, outputPerCall: 0);
        Assert.True(current.IsSuccess, current.IsFailure ? current.Error.Code : null);
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(binding.ScopeTenantId!.Value);
            var previous = AssistantFinancialOperation.Create(Guid.CreateVersion7(), binding, AssistantKeyFunding.PlatformKey,
                DateOnly.FromDateTime(NowUtc), 50, null, null, Usd(0m), Price(), null, NowUtc.AddMinutes(1));
            previous.MarkInvoked();
            previous.Complete(NowUtc.AddMinutes(1));
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<IAssistantFinanceRepository>().Add(previous);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        using var usage = await operatorClient.GetFromJsonAsync<JsonDocument>("/api/platform/assistant/usage?month=2027-02", Ct);
        var personal = Assert.Single(usage!.RootElement.GetProperty("rows").GetProperty("items").EnumerateArray(),
            row => row.GetProperty("kind").GetString() == "personal");
        Assert.Equal(JsonValueKind.Object, personal.GetProperty("monthlyBudget").ValueKind);
        Assert.Equal(10m, personal.GetProperty("monthlyBudget").GetProperty("amount").GetDecimal());
    }

    private static WebApplicationFactory<Program> WithClock(ApiFactory factory, FakeTimeProvider clock) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock))));

    private static async Task<Result<AssistantFinancialOperation>> ReserveAsync(WebApplicationFactory<Program> host,
        AssistantFinancialBinding binding, AssistantPriceSnapshot price, Guid operationId, decimal budget)
    {
        using var scope = host.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = binding.ScopeTenantId is { } id ? services.GetRequiredService<ITenantScope>().Enter(id) : null;
        var guard = services.GetRequiredService<AssistantLimitGuard>();
        var admission = new AssistantFinanceAdmission(operationId, binding, AssistantMode.PlatformKey, 50, Usd(budget), "UTC", price, null);
        return await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
            ct => guard.ReserveAsync(admission, ct), CommitPolicy.OnSuccess, Ct);
    }

    private static async Task<Result<AssistantFinancialOperation>> ReserveAndCompleteAsync(WebApplicationFactory<Program> host,
        AssistantFinancialBinding binding, AssistantPriceSnapshot price, decimal budget, int calls, int inputPerCall, int outputPerCall)
    {
        var opId = Guid.CreateVersion7();
        var reserved = await ReserveAsync(host, binding, price, opId, budget);
        if (reserved.IsFailure) return reserved;
        var completed = await CompleteAsync(host, binding, opId, calls, inputPerCall, outputPerCall);
        return completed.IsSuccess ? reserved : completed.Error;
    }

    private static async Task<Result> CompleteAsync(WebApplicationFactory<Program> host, AssistantFinancialBinding binding, Guid opId,
        int calls, int inputPerCall, int outputPerCall)
    {
        using var scope = host.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = binding.ScopeTenantId is { } id ? services.GetRequiredService<ITenantScope>().Enter(id) : null;
        var writer = services.GetRequiredService<AssistantUsageWriter>();
        var uow = services.GetRequiredService<IUnitOfWork>();
        return await uow.ExecuteInTransactionAsync(async ct =>
        {
            for (var sequence = 1; sequence <= calls; sequence++)
            {
                var begun = await writer.BeginCallAsync(binding, opId, sequence, false, ct);
                if (begun.IsFailure) return begun.Error;
                var recorded = await writer.RecordUsageAsync(binding, opId, sequence,
                    new(inputPerCall, outputPerCall, 0, 0, 0, 0, null, true), ct);
                if (recorded.IsFailure) return recorded;
            }
            return await writer.CompleteAsync(binding, opId, ct);
        }, CommitPolicy.OnSuccess, Ct);
    }
}
