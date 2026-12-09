using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Services.Integrations;

internal sealed class IntegrationsFeatureDefinitionContributor : IFeatureDefinitionContributor
{
    public IReadOnlyList<FeatureDefinition> Definitions { get; } =
        [new(IntegrationsFeature.Key, FeatureScope.Business, DefaultEnabled: false)];
}
