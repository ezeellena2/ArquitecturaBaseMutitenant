using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Proyecta los plazos y las revisiones inmediatamente anterior o igual y posterior al corte del módulo.</summary>
internal interface IModulePriceReader
{
    Task<ModulePriceSnapshotRow> ReadAsync(string key, DateTime nowUtc, CancellationToken ct);
}
