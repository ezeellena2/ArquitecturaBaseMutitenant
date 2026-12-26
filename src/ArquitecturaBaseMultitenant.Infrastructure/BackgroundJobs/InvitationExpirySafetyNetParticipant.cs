using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Al arrancar una copia, o cuando vuelve RabbitMQ, deja otra vez el aviso de las invitaciones que vencen o vencieron sin registrarse
/// (trabajo 4): las que emitió la versión anterior y las que se perdieron con la cola. Entra solo a las organizaciones que tienen alguna.
/// Una falla no frena a las demás, y al final se propaga: si fue la base, hay que repetir la vuelta. Nunca corre por reloj.
/// </summary>
internal sealed partial class InvitationExpirySafetyNetParticipant(
    TenantJobRunner runner,
    TimeProvider clock,
    ILogger<InvitationExpirySafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    /// <summary>También las que vencen más adelante, sea cuando sea.</summary>
    private static readonly DateTime EveryDateUtc = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);

    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        var organizationIds = await runner.RunInScopeAsync(null, (services, ct) => services.GetRequiredService<IInvitationRetentionRepository>()
            .ListOrganizationIdsWithUnrecordedExpiriesAsync(EveryDateUtc, ct), cancellationToken);
        // Cada carril ya deja su falla en el registro, con su organización.
        if (!await CleanupDrain.RunAllAsync(clock, [.. organizationIds.Select(Lane)], _ => { }, cancellationToken))
            CleanupDrain.LogUnfinished(logger, nameof(InvitationExpirySafetyNetParticipant));
    }

    private CleanupLane Lane(Guid organizationId)
    {
        DateTime? after = null;
        return runner.Lane(organizationId, async (services, ct) =>
        {
            var requested = await services.GetRequiredService<IInvitationExpiryService>().RequestPendingAsync(after, ct);
            if (requested.IsFailure) LogFailed(logger, requested.Error.Code);
            after = requested.IsSuccess ? requested.Value : null;
            return after is not null;
        }, rethrow: true);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Invitation expiry recovery failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
