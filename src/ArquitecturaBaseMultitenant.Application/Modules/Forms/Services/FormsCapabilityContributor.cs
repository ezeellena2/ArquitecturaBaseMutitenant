using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Profile;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormsCapabilityContributor(ICurrentUser user) : IModuleCapabilityContributor
{
    public Task<IReadOnlyList<ModuleCapabilityResponse>> ListAsync(CancellationToken cancellationToken)
    {
        // B13 activa la capacidad cuando el almacenamiento está configurado y la organización tiene Forms.
        IReadOnlyList<ModuleCapabilityResponse> capabilities = user.Access == Access.Business
            ? [new ModuleCapabilityResponse("form-files", Available: false, CanConfigure: false, CanReadUsage: false)]
            : [];
        return Task.FromResult(capabilities);
    }
}
