using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Declara el Asistente para personas y organizaciones con los textos de su propio catálogo.</summary>
internal sealed class AssistantFeatureDefinitionContributor : IFeatureDefinitionContributor
{
    public ResourceManager Texts => AssistantTexts.ResourceManager;
    public IReadOnlyList<FeatureDefinition> Definitions { get; } = [new("assistant", FeatureScope.Both, false)];
}
