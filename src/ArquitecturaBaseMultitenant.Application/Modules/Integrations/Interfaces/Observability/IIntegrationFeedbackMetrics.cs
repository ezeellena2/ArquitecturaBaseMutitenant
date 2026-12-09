using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Observability;

/// <summary>Registra el tipo y la herramienta canónica, sin etiquetas que identifiquen a la organización.</summary>
public interface IIntegrationFeedbackMetrics
{
    void Received(IntegrationFeedbackKind kind, string? tool);
}
