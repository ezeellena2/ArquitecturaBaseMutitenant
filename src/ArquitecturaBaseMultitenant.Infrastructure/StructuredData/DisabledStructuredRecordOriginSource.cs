using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>
/// Sin un canal de mensajería instalado una respuesta no tiene origen (E15, B7): se registra con <c>TryAdd</c>, y el módulo que manda
/// los formularios la reemplaza con la suya.
/// </summary>
internal sealed class DisabledStructuredRecordOriginSource : IStructuredRecordOriginSource
{
    public Task<StructuredRecordOrigin?> FindAsync(string sourceKey, CancellationToken ct) =>
        Task.FromResult<StructuredRecordOrigin?>(null);
}
