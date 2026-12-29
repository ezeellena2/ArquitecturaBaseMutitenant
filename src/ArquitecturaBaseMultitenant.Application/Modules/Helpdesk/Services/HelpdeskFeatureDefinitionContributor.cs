using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Ofrece Soporte a las organizaciones sin habilitarlo hasta que Plataforma lo conceda.</summary>
internal sealed class HelpdeskFeatureDefinitionContributor : IFeatureDefinitionContributor
{
    public ResourceManager Texts => HelpdeskTexts.ResourceManager;
    public IReadOnlyList<FeatureDefinition> Definitions { get; } =
        [new(HelpdeskFeature.Key, FeatureScope.Business, DefaultEnabled: false)];
}
