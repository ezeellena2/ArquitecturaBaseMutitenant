using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Estado vigente que devuelve el adaptador de identidad del servidor para esta petición.</summary>
public sealed record HelpdeskVideoSession(Guid SessionId, Guid UserId, Access Access, Guid? TenantId, DateTime ExpiresAtUtc)
{
    public override string ToString() => nameof(HelpdeskVideoSession);
}

/// <summary>Permiso opaco destinado exclusivamente al transporte privado de reproducción.</summary>
public sealed record HelpdeskVideoReceipt(string Proof, DateTime ExpiresAtUtc)
{
    public override string ToString() => nameof(HelpdeskVideoReceipt);
}
