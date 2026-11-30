using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>Readiness local: informa si el módulo está configurado, sin consultar la base ni enviar mensajes a Meta.</summary>
internal sealed class WhatsAppHealthCheck(IWhatsAppAvailability availability) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(availability.IsEnabled
            ? HealthCheckResult.Healthy("WhatsApp configured.")
            : HealthCheckResult.Healthy("WhatsApp disabled."));
    }
}
