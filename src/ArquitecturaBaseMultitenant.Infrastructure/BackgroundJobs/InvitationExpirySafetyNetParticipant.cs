using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Al arrancar una copia, o cuando vuelve RabbitMQ, deja otra vez el aviso de las invitaciones que vencen o vencieron sin registrarse
/// (trabajo 4): las que emitió la versión anterior y las que se perdieron con la cola. Entra solo a las organizaciones que tienen alguna
/// y una falla no frena a las demás. Nunca corre por reloj.
/// </summary>
internal sealed partial class InvitationExpirySafetyNetParticipant(
    IServiceScopeFactory scopes,
    TenantJobRunner runner,
    ILogger<InvitationExpirySafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    /// <summary>También las que vencen más adelante, sea cuando sea.</summary>
    private static readonly DateTime EveryDateUtc = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);

    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> organizationIds;
        await using (var discovery = scopes.CreateAsyncScope())
            organizationIds = await discovery.ServiceProvider.GetRequiredService<IInvitationRetentionRepository>()
                .ListOrganizationIdsWithUnrecordedExpiriesAsync(EveryDateUtc, cancellationToken);
        await runner.RunAsync(organizationIds, async (services, ct) =>
        {
            var requested = await services.GetRequiredService<IInvitationExpiryService>().RequestPendingAsync(ct);
            if (requested.IsFailure) LogFailed(logger, requested.Error.Code);
        }, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Invitation expiry recovery failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
