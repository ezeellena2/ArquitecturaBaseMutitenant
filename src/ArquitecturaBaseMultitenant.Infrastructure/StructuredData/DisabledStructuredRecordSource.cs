using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>
/// Sin el almacén de respuestas instalado, devuelve una lista vacía de tarjetas.
/// </summary>
internal sealed class DisabledStructuredRecordSource : IStructuredRecordSource
{
    public Task<IReadOnlyList<StructuredRecordCard>> ReadAsync(IReadOnlyCollection<Guid> recordIds, string culture, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recordIds);
        ArgumentException.ThrowIfNullOrWhiteSpace(culture);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<StructuredRecordCard>>([]);
    }
}
