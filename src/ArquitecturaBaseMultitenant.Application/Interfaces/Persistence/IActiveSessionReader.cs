using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Comprueba una sesión autenticada en el índice global sin devolver perfil, contactos ni otras membresías.</summary>
public interface IActiveSessionReader
{
    Task<bool> IsActiveAsync(Guid userId, Access access, Guid? tenantId, TenantKind? kind, CancellationToken ct);
}
