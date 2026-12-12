using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>Contador técnico sin datos de contacto, aislado por organización.</summary>
internal sealed class WindowQuotaCounter : ITenantOwned
{
    private WindowQuotaCounter() { }

    public Guid TenantId { get; private set; }
    public WindowQuotaPurpose Purpose { get; private set; }
    public string WindowKey { get; private set; } = null!;
    public string SubjectHash { get; private set; } = null!;
    public int Count { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
}
