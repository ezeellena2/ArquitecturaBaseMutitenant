using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>
/// Deja, en la transacción que fija el vencimiento de una credencial, el aviso para cuando entre en su última semana (trabajo 10). Si ya
/// entró, sale enseguida. Una rotación deja el suyo, y el anterior no encuentra nada que avisar.
/// </summary>
internal sealed class IntegrationCredentialExpiryIssuer(IIntegrationCredentialExpiryRepository expiries, IMessageQueue queue,
    ITenantContext tenant, TimeProvider clock)
{
    internal Task ScheduleAsync(DateTime expiresAtUtc, CancellationToken ct)
    {
        var dueUtc = MessageQueueExtensions.NoticeTime(expiresAtUtc.AddDays(-IntegrationCredential.ExpiryNoticeDays), TimeSpan.FromSeconds(1));
        return queue.SendAtAsync(new CheckIntegrationCredentialExpiries(tenant.RequiredTenantId, dueUtc), dueUtc,
            clock.GetUtcNow().UtcDateTime, ct);
    }

    /// <summary>El de cada credencial vigente de la organización que todavía no se avisó.</summary>
    internal async Task SchedulePendingAsync(CancellationToken ct)
    {
        foreach (var expiresAtUtc in await expiries.ListUnreportedDatesAsync(clock.GetUtcNow().UtcDateTime, ct))
            await ScheduleAsync(expiresAtUtc, ct);
    }
}
