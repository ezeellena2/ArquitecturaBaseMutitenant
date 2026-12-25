using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Registra en la auditoría de cada organización, también de una suspendida o cerrada, las invitaciones que vencieron pendientes,
/// una sola vez y con la fecha en que vencieron. Descubre primero qué organizaciones tienen filas vencidas sin registrar (KAN-456) y
/// entra con <see cref="TenantJobRunner"/> solo a esas; cada tanda va en su transacción y una falla no frena a las demás.
/// </summary>
internal sealed partial class InvitationExpiryJob(
    IServiceScopeFactory scopes,
    TenantJobRunner runner,
    TimeProvider clock,
    ILogger<InvitationExpiryJob> logger) : IScheduledJob
{
    public static string Id => "invitations.expiry";

    public static string Cron => "15 * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> tenantIds;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            tenantIds = await discovery.ServiceProvider
                .GetRequiredService<IInvitationRetentionRepository>()
                .ListOrganizationIdsWithUnrecordedExpiriesAsync(clock.GetUtcNow().UtcDateTime, ct);
        }

        await CleanupDrain.RunAsync(clock, [.. tenantIds.Select(tenantId => runner.Lane(tenantId, async (services, token) =>
        {
            var mayHaveMore = await services.GetRequiredService<IInvitationExpiryService>().RecordExpiredAsync(token);
            if (mayHaveMore.IsSuccess) return mayHaveMore.Value;
            LogFailed(logger, mayHaveMore.Error.Code);
            return false;
        }))], ct);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Invitation expiry recording failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
