using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Trabajo 16: la pasada diaria tiene que borrar lo que entra en un día aunque muchas organizaciones tengan chats atrasados. Cada lote
/// tarda 100 ms en un reloj de prueba: el reparto se comprueba sin una base ni una carga real.
/// </summary>
public sealed class WhatsAppMessageRetentionCapacityTests
{
    private const int Organizations = 1000;
    private const int BatchSize = 100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task With_a_thousand_organizations_behind_the_technical_messages_of_the_day_are_still_purged()
    {
        var clock = new FakeTimeProvider();
        var retention = new EndlessChats(clock, technicalMessages: 50_000);
        await using var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton<IWhatsAppMessageRetentionService>(retention)
            .AddSingleton<ITenantScope>(retention)
            .AddSingleton(DispatchProxy.Create<IWhatsAppChatRetentionRepository, DueOrganizations>())
            .BuildServiceProvider();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var job = new WhatsAppMessageRetentionJob(scopes, new TenantJobRunner(scopes, NullLogger<TenantJobRunner>.Instance),
            NullLogger<WhatsAppMessageRetentionJob>.Instance);

        await job.RunOnceAsync(Ct);

        Assert.Equal(0, retention.TechnicalLeft);
        // Y ninguna organización se queda sin su turno, aunque ninguna termine.
        Assert.Equal(Organizations, retention.Entered.Count);
        Assert.InRange(retention.Entered.Values.Max() - retention.Entered.Values.Min(), 0, 1);
    }

    /// <summary>El descubrimiento devuelve mil organizaciones. La corrida no usa nada más de este puerto.</summary>
    public class DueOrganizations : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(IWhatsAppChatRetentionRepository.ListOrganizationIdsWithExpiredChatsAsync)
                ? Task.FromResult<IReadOnlyList<Guid>>([.. Enumerable.Range(0, Organizations).Select(_ => Guid.CreateVersion7())])
                : throw new NotSupportedException();
    }

    private sealed class EndlessChats(FakeTimeProvider clock, int technicalMessages) : IWhatsAppMessageRetentionService, ITenantScope, IDisposable
    {
        public int TechnicalLeft { get; private set; } = technicalMessages;

        public Dictionary<Guid, int> Entered { get; } = [];

        public Task<Result<WhatsAppExpiredMessagesPlan>> PlanExpiredMessagesAsync(IReadOnlyCollection<Guid> excludedIds, CancellationToken ct) =>
            BatchAsync(new WhatsAppExpiredMessagesPlan([.. Enumerable.Range(0, Math.Min(BatchSize, TechnicalLeft)).Select(_ => Guid.CreateVersion7())], []));

        public Task<Result<IReadOnlyList<Guid>>> PurgeExpiredMessagesAsync(IReadOnlyCollection<Guid> candidateIds, CancellationToken ct)
        {
            TechnicalLeft -= candidateIds.Count;
            return BatchAsync<IReadOnlyList<Guid>>([.. candidateIds]);
        }

        public Task<Result> ConsolidateOrganizationMessagesAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<Result<int>> ClearExpiredTextsAsync(CancellationToken ct) => BatchAsync(0);

        public Task<Result<int>> PurgeExpiredQuotaIpsAsync(CancellationToken ct) => BatchAsync(0);

        public Task<Result<int>> ClearExpiredPlatformChatsAsync(CancellationToken ct) => BatchAsync(0);

        public Task<Result<int>> ClearExpiredOrganizationChatsAsync(CancellationToken ct, WhatsAppPrefillProgress? progress = null) =>
            BatchAsync(BatchSize);

        public IDisposable Enter(Guid tenantId)
        {
            Entered[tenantId] = Entered.GetValueOrDefault(tenantId) + 1;
            return this;
        }

        public IDisposable Enter(Guid tenantId, TenantKind kind) => Enter(tenantId);

        public void Dispose()
        {
        }

        private Task<Result<T>> BatchAsync<T>(T value)
        {
            clock.Advance(TimeSpan.FromMilliseconds(100));
            return Task.FromResult(Result.Success(value));
        }
    }
}
