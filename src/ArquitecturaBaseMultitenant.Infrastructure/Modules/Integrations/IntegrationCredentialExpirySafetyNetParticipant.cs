using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations;

/// <summary>
/// Al arrancar una copia, o cuando vuelve RabbitMQ, deja otra vez el aviso de las credenciales vigentes que todavía no se avisaron (trabajo
/// 10): las que creó la versión anterior y las que se perdieron con la cola. Nunca corre por reloj.
/// </summary>
internal sealed partial class IntegrationCredentialExpirySafetyNetParticipant(
    IServiceScopeFactory scopes,
    TenantJobRunner runner,
    TimeProvider clock,
    ILogger<IntegrationCredentialExpirySafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    /// <summary>También las que vencen más adelante, sea cuando sea.</summary>
    private static readonly DateTime EveryDateUtc = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);

    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> organizationIds;
        await using (var discovery = scopes.CreateAsyncScope())
            organizationIds = await discovery.ServiceProvider.GetRequiredService<IIntegrationCredentialExpiryRepository>()
                .ListOrganizationsAsync(clock.GetUtcNow().UtcDateTime, EveryDateUtc, cancellationToken);
        await runner.RunAsync(organizationIds, async (services, ct) =>
        {
            var requested = await services.GetRequiredService<IIntegrationCredentialExpiryService>().RequestPendingAsync(ct);
            if (requested.IsFailure) LogFailed(logger, requested.Error.Code);
        }, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Integration credential expiry recovery failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
