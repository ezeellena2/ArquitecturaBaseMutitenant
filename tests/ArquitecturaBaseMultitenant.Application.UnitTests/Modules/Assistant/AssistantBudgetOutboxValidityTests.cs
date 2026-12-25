using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Settings;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// ADR 0066 (enmienda 2026-12-08, KAN-471): comprueba que los avisos de presupuesto del Asistente encolen con la vigencia de
/// avisos y alertas de cuenta (<c>24 h</c> por defecto).
/// </summary>
public sealed class AssistantBudgetOutboxValidityTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 8, 16, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(8)]
    [InlineData(31)]
    [InlineData(32)]
    public async Task Budget_alert_enqueues_with_account_notices_and_alerts_validity(int day)
    {
        var now = NowUtc.AddDays(day - 8);
        var clock = new FakeTimeProvider(new DateTimeOffset(now, TimeSpan.Zero));
        var tenantId = Guid.CreateVersion7();
        var startUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var month = AssistantBudgetMonth.Create(tenantId, new DateOnly(2026, 12, 1), "UTC", startUtc, startUtc.AddMonths(1));
        var ars = CurrencyCode.Create("ARS").Value;
        var alert = AssistantBudgetAlert.Create(
            tenantId,
            month.Id,
            AssistantKeyFunding.PlatformKey,
            80,
            new Money(80m, ars),
            new Money(100m, ars));

        var outbox = new RecordingOutbox();
        var catalog = new JsonReferenceDataCatalog();
        var platformSettings = InterfaceStub.Of<IPlatformSettingsReader>(new()
        {
            [nameof(IPlatformSettingsReader.FindAsync)] = _ => Task.FromResult<PlatformSettingsRow?>(
                new PlatformSettingsRow(
                    ConsumerSignupMode.Open,
                    BusinessSignupMode.Open,
                    MaxOwnedOrganizations: 5,
                    AccountDeletionGraceDays: 30,
                    SupportEmail: Email.Create("soporte@example.test").Value)),
        });
        var tenants = InterfaceStub.Of<ITenantReader>(new()
        {
            [nameof(ITenantReader.FindByIdAsync)] = _ => Task.FromResult<TenantRow?>(
                new TenantRow(tenantId, TenantKind.Business, TenantStatus.Active, "Delta Norte")),
        });
        var finance = InterfaceStub.Of<IAssistantFinanceRepository>(new()
        {
            [nameof(IAssistantFinanceRepository.GetMonthAsync)] = _ => Task.FromResult<AssistantBudgetMonth?>(month),
        });
        var origin = InterfaceStub.Of<IPublicOrigin>(new()
        {
            [nameof(IPublicOrigin.Absolute)] = args => $"https://example.test/{args[0]}",
        });
        var renderer = InterfaceStub.Of<IAssistantBudgetEmailRenderer>(new()
        {
            [nameof(IAssistantBudgetEmailRenderer.RenderAsync)] = _ =>
                Task.FromResult(new EmailMessage("soporte@example.test", "Tope", "<p>80%</p>", "80%")),
        });
        var notices = new AssistantBudgetAlertNoticeBuilder(
            InterfaceStub.Of<ITenantAdminReader>([]),
            platformSettings,
            InterfaceStub.Of<IUserRepository>([]),
            new UserCultureResolver(catalog),
            tenants,
            InterfaceStub.Of<ITenantFeatureReader>(new()
            {
                [nameof(ITenantFeatureReader.ListAsync)] = _ => Task.FromResult<IReadOnlyList<TenantFeatureRow>>(
                    [new TenantFeatureRow(AssistantFeature.Key, true, TenantFeatureSource.Manual, null, 1)]),
            }),
            origin);
        var notifier = new AssistantBudgetNotifier(
            InterfaceStub.Of<IAssistantBudgetAlertRepository>(new()
            {
                [nameof(IAssistantBudgetAlertRepository.TrackDelivery)] = _ => null,
            }),
            finance,
            notices,
            outbox,
            renderer,
            OutboxValidityPolicy.Default,
            InterfaceStub.Of<IMessageQueue>([]),
            clock);

        await notifier.EnqueueAsync(alert, Ct);

        if (now >= month.EndUtc)
        {
            Assert.Empty(outbox.Options);
            Assert.Null(alert.EnqueuedAtUtc);
            Assert.Equal(month.EndUtc, alert.ExpiredAtUtc);
            return;
        }
        var option = Assert.Single(outbox.Options);
        Assert.Equal(tenantId, option.TenantId);
        Assert.Equal(day == 31 ? month.EndUtc : now.AddHours(24), option.DiscardAfterUtc);
        Assert.Equal(now, alert.EnqueuedAtUtc);
    }

    private sealed class RecordingOutbox : IOutbox
    {
        public List<OutboxEnqueueOptions> Options { get; } = [];

        public Guid Enqueue(string channel, string payload, Guid? userId = null, OutboxEnqueueOptions? options = null)
        {
            Options.Add(options ?? throw new ArgumentNullException(nameof(options)));
            return Guid.CreateVersion7();
        }

        public Task<IReadOnlySet<Guid>> WithdrawAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
