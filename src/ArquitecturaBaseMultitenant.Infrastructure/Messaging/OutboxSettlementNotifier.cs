using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

/// <summary>Observa el estado confirmado en un scope nuevo, sin acoplar el resultado del transporte al aviso.</summary>
internal sealed class OutboxSettlementNotifier(IAfterCommit afterCommit, TenantJobRunner runner,
    IEnumerable<IOutboxDeliveryObserver> observers)
{
    internal void Schedule(OutboxMessage message)
    {
        var channel = message.Channel;
        if (!observers.Any(observer => observer.Key == channel && observer.ObservesSettlements)) return;

        var messageId = message.Id;
        var tenantId = message.TenantId;
        afterCommit.Add(ct => runner.RunInScopeAsync(tenantId, async (services, token) =>
        {
            await services.GetRequiredService<IOutboxDispatchService>().RecordSettlementAsync(channel, messageId, token);
        }, ct));
    }
}
