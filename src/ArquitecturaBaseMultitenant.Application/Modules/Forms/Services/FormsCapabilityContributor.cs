using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Profile;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormsCapabilityContributor(ICurrentUser user, IFeatureService features, IFileStorageStatus storage)
    : IModuleCapabilityContributor
{
    public async Task<IReadOnlyList<ModuleCapabilityResponse>> ListAsync(CancellationToken cancellationToken)
    {
        if (user.Access != Access.Business) return [];
        var available = storage.IsConfigured && await features.IsEnabledAsync("forms", cancellationToken);
        return [new ModuleCapabilityResponse("form-files", available, CanConfigure: false, CanReadUsage: false)];
    }
}
