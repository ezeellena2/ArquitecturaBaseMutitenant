using System.Resources;
using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;

/// <summary>Cada módulo aporta sus claves y el recurso local de nombre, descripción y efecto de apagarlo.</summary>
public interface IFeatureDefinitionContributor
{
    IReadOnlyList<FeatureDefinition> Definitions { get; }
    ResourceManager Texts { get; }
}
