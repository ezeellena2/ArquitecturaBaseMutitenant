using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations;

/// <summary>
/// Al arrancar una copia, o cuando vuelve RabbitMQ, deja otra vez el aviso de las credenciales vigentes que todavía no se avisaron (trabajo
/// 10): las que creó la versión anterior y las que se perdieron con la cola. Una falla no frena a las demás organizaciones, y al final se
/// propaga: si fue la base, hay que repetir la vuelta. Nunca corre por reloj.
/// </summary>
internal sealed partial class IntegrationCredentialExpirySafetyNetParticipant(
    TenantJobRunner runner,
    TimeProvider clock,
    ILogger<IntegrationCredentialExpirySafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    /// <summary>También las que vencen más adelante, sea cuando sea.</summary>
    private static readonly DateTime EveryDateUtc = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);

    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        var organizationIds = await runner.RunInScopeAsync(null, (services, ct) => services.GetRequiredService<IIntegrationCredentialExpiryRepository>()
            .ListOrganizationsAsync(clock.GetUtcNow().UtcDateTime, EveryDateUtc, ct), cancellationToken);
        var lanes = organizationIds.Select(organizationId => runner.Lane(organizationId, async (services, ct) =>
        {
            var requested = await services.GetRequiredService<IIntegrationCredentialExpiryService>().RequestPendingAsync(ct);
            if (requested.IsFailure) LogFailed(logger, requested.Error.Code);
            return false;
        }, rethrow: true));
        // Cada carril ya deja su falla en el registro, con su organización.
        if (!await CleanupDrain.RunAllAsync(clock, [.. lanes], _ => { }, cancellationToken))
            CleanupDrain.LogUnfinished(logger, nameof(IntegrationCredentialExpirySafetyNetParticipant));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Integration credential expiry recovery failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
