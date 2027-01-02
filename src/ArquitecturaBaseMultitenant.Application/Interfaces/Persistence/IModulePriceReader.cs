using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Proyecta los plazos y las revisiones inmediatamente anterior o igual y posterior al corte del módulo.</summary>
public interface IModulePriceReader
{
    Task<ModulePriceSnapshotRow> ReadAsync(string key, DateTime nowUtc, CancellationToken ct);

    /// <summary>Lo mismo para varios módulos en una sola consulta. Los que no tienen precio no vienen.</summary>
    Task<(ModuleTermsRow Terms, IReadOnlyDictionary<string, (ModulePublishedPriceRow? Current, ModulePublishedPriceRow? Next)> Prices)>
        ListAsync(IReadOnlyCollection<string> keys, DateTime nowUtc, CancellationToken ct);

    /// <summary>La serie completa de un módulo, por página y de la vigencia más nueva a la más vieja, con el motivo interno.</summary>
    Task<PagedResult<ModulePriceHistoryRow>> ListHistoryAsync(string key, PagedRequest page, CancellationToken ct);
}
