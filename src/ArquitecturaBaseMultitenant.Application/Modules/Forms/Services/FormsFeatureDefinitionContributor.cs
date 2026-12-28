using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>La funcionalidad <c>forms</c>: solo de organizaciones y apagada por defecto (C13).</summary>
internal sealed class FormsFeatureDefinitionContributor : IFeatureDefinitionContributor
{
    public ResourceManager Texts => FormsTexts.ResourceManager;
    public IReadOnlyList<FeatureDefinition> Definitions { get; } = [new("forms", FeatureScope.Business, false)];
}
