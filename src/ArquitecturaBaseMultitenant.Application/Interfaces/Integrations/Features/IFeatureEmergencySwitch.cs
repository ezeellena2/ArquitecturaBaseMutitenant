namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;

/// <summary>Corte de emergencia global de un módulo instalado, independiente del derecho de uso.</summary>
public interface IFeatureEmergencySwitch
{
    bool IsDisabled(string key);
}
