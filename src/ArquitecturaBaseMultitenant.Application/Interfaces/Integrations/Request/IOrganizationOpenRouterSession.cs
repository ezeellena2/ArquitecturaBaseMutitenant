using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;

/// <summary>
/// Acredita la sesión web empresarial actual y, si se exige, su autenticación reciente.
/// Deniega otros canales o sesiones vencidas. No concede permisos ni acepta datos del cuerpo.
/// </summary>
internal interface IOrganizationOpenRouterSession
{
    Task<Result<OrganizationOpenRouterActor>> ReadAsync(bool requireRecent, CancellationToken ct);
}
