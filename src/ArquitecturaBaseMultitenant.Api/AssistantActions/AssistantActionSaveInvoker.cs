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
        if (source is null || writer is null) return CapabilityErrors.NotAvailable;
        var saved = await invoker.InvokeAsync(source, new ActionSaveInvoker.Destination(writer), confirmed, caller, request, ct);
        // El chat no muestra lo guardado a quien perdió el acceso: recibe el mismo error que al empezar, y la propuesta dice cómo quedó.
        return saved is { IsSuccess: true, Value.Withheld: { } hidden } ? hidden : saved;
    }

    public async Task<Result<AssistantActionSaved?>> RecoverAsync(AssistantActionResolution confirmed, IdempotentRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(confirmed);
        ArgumentNullException.ThrowIfNull(request);
        var saved = await invoker.RecoverAsync(confirmed, caller, request, ct);
        return saved is { IsSuccess: true, Value.Withheld: { } hidden } ? hidden : saved;
    }
}
