using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Qué precio cubre a cada organización. Sin suscripciones todavía, ninguna tiene plan y rige la excepción o el máximo.</summary>
internal sealed class ModuleCoverageReader : IModuleCoverageReader
{
    // shortcut: no hay contratos que leer, la entrega 4 lo cambia por la lectura de ModuleSubscriptions.
    public Task<IReadOnlyList<ModuleCoverageRow>> ListAsync(Guid organizationId, IReadOnlyCollection<string> modules, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ModuleCoverageRow>>([]);
}
