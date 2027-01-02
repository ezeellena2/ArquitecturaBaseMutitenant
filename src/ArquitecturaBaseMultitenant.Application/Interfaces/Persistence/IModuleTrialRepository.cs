using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Registro de pruebas de la organización activa. Se escribe con el módulo ya bloqueado.</summary>
public interface IModuleTrialRepository
{
    Task<bool> ExistsAsync(string key, CancellationToken ct);
    void Add(ModuleTrial trial);
}
