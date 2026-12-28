using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using Microsoft.Extensions.Configuration;

namespace ArquitecturaBaseMultitenant.Infrastructure.Features;

/// <summary>Solo el valor explícito false corta el módulo. La configuración de filtros no lo apaga.</summary>
internal sealed class FeatureEmergencySwitch(IConfiguration configuration) : IFeatureEmergencySwitch
{
    public bool IsDisabled(string key) =>
        bool.TryParse(configuration[$"FeatureManagement:{key}"], out var enabled) && !enabled;
}
