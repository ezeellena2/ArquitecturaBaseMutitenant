using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Ofrece las integraciones solo a organizaciones y aporta los textos de su catálogo.</summary>
internal sealed class IntegrationsFeatureDefinitionContributor : IFeatureDefinitionContributor
{
    public ResourceManager Texts => IntegrationsTexts.ResourceManager;
    public IReadOnlyList<FeatureDefinition> Definitions { get; } =
        [new(IntegrationsFeature.Key, FeatureScope.Business, DefaultEnabled: false)];
}
