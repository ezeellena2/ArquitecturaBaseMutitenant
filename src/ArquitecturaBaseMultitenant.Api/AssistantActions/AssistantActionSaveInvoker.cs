using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.AssistantActions;

/// <summary>
/// Abre a Application el guardado común de las acciones: encuentra la fuente y el único escritor de la ruta declarada, y usa la
/// autorización del canal que está entrando. Sin escritor, la acción no se puede guardar fuera de la pantalla.
/// </summary>
internal sealed class AssistantActionSaveInvoker(ActionSaveInvoker invoker, IEnumerable<IAssistantActionSource> sources,
    IEnumerable<IAssistantActionWriter> writers, ICapabilityCaller caller) : IAssistantActionSaveInvoker
{
    public async Task<Result<AssistantActionSaved>> SaveAsync(AssistantActionResolution confirmed, IdempotentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(confirmed);
        ArgumentNullException.ThrowIfNull(request);
        var source = sources.OfType<IAssistantActionSaveSource>().SingleOrDefault(candidate => candidate.Definitions.Contains(confirmed.Action));
        var writer = writers.SingleOrDefault(candidate => candidate.SaveRoutes.Contains(confirmed.Action.SaveRoute, StringComparer.Ordinal));
        return source is null || writer is null ? CapabilityErrors.NotAvailable
            : await invoker.InvokeAsync(source, new ActionSaveInvoker.Destination(writer), confirmed, caller, request, ct);
    }

    public Task<Result<AssistantActionSaved?>> RecoverAsync(AssistantActionResolution confirmed, IdempotentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(confirmed);
        ArgumentNullException.ThrowIfNull(request);
        return invoker.RecoverAsync(confirmed, caller, request, ct);
    }
}
