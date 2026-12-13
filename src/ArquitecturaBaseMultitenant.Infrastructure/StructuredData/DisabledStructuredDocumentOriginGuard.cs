using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

internal sealed class DisabledStructuredDocumentOriginGuard : IStructuredDocumentOriginGuard
{
    public Task<bool> IsCurrentAsync(StructuredDocumentOrigin origin, CancellationToken ct) => Task.FromResult(false);
}
