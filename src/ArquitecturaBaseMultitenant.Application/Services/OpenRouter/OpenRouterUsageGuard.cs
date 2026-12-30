using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Relee la autorización al seleccionar, antes de cada intento y antes de devolver su resultado.</summary>
internal sealed class OpenRouterUsageGuard(IOpenRouterUsageSource source)
{
    internal async Task<Result<OpenRouterUsageBinding>> ResolveAsync(OpenRouterUsageRequest request, CancellationToken ct)
    {
        var current = await ReadAsync(request, ct);
        return current is null ? AccessErrors.Wrong : OpenRouterUsagePolicy.Resolve(request, current);
    }

    /// <summary>Una entrega diferida vuelve a comprobar el mismo vínculo en el momento de entregar.</summary>
    internal async Task<Result> RevalidateAsync(OpenRouterUsageBinding binding, CancellationToken ct)
    {
        var current = await ReadAsync(binding.Request, ct);
        return current is null ? AccessErrors.Wrong : OpenRouterUsagePolicy.Revalidate(binding, current);
    }

    /// <summary>
    /// Un solo intento sobre la versión exacta del vínculo. El consumidor conserva ese vínculo para conciliar
    /// lo ya ejecutado aunque se deniegue la respuesta. Nunca repetir una llamada con resultado incierto.
    /// </summary>
    internal async Task<Result<T>> ExecuteAsync<T>(OpenRouterUsageBinding binding,
        Func<OpenRouterUsageBinding, CancellationToken, Task<Result<T>>> attempt, CancellationToken ct)
    {
        var allowed = await RevalidateAsync(binding, ct);
        if (allowed.IsFailure) return allowed.Error;

        ct.ThrowIfCancellationRequested();
        var response = await attempt(binding, ct);
        var delivery = await RevalidateAsync(binding, ct);
        return delivery.IsFailure ? delivery.Error : response;
    }

    private async Task<OpenRouterUsageScope?> ReadAsync(OpenRouterUsageRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var current = await source.ReadAsync(request, ct);
        ct.ThrowIfCancellationRequested();
        return current;
    }
}
