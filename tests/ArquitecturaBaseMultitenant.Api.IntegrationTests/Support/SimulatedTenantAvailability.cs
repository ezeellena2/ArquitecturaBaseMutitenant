using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// El estado simulado de las organizaciones (E10-H, K1): fuera de las pruebas nadie recibe esos errores hasta que haya traslados.
/// La que nadie tocó responde como siempre, así una prueba comprueba también a la vecina.
/// </summary>
internal sealed class SimulatedTenantAvailability : ITenantAvailability
{
    private readonly ConcurrentDictionary<Guid, TenantAvailability> _current = new();

    public Task<TenantAvailability> GetAsync(Guid tenantId, CancellationToken cancellationToken) =>
        Task.FromResult(Current(tenantId));

    public void Set(Guid tenantId, TenantAvailabilityState state) =>
        _current[tenantId] = Current(tenantId) with { State = state };

    /// <summary>Termina el mantenimiento: sus datos se movieron y las sesiones de antes tienen que volver a entrar.</summary>
    public void Reopen(Guid tenantId) =>
        _current[tenantId] = new TenantAvailability(TenantAvailabilityState.Available, Current(tenantId).Revision + 1);

    private TenantAvailability Current(Guid tenantId) => _current.GetValueOrDefault(tenantId, TenantAvailability.Always);
}
