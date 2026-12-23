using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Actualiza los vínculos de la publicación y agenda revisiones en la transacción del llamador.</summary>
internal sealed class WhatsAppFlowResolutionWriter(
    IWhatsAppFlowBindingRepository repository, ITenantContext tenant, IMessageQueue queue, TimeProvider clock)
{
    public async Task ResolveAsync(Guid publicationId, bool published, CancellationToken ct)
    {
        var bindings = await repository.ListByPublicationForUpdateAsync(publicationId, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        foreach (var binding in bindings)
        {
            if (binding.State == WhatsAppFlowBindingState.Published) continue;
            if (published) binding.MarkPublished(nowUtc);
            else if (binding.State != WhatsAppFlowBindingState.Failed)
                binding.MarkFailed(binding.Step, binding.ErrorCode, nowUtc);
        }
    }

    public Task ScheduleRetirementCheckAsync(CancellationToken ct) =>
        queue.SendAsync(new CheckWhatsAppFlowDeprecation(tenant.RequiredTenantId), ct);
}
