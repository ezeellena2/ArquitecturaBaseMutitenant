using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Registra en la auditoría de cada organización activa las invitaciones que vencieron pendientes, una sola vez y con
/// la fecha en que vencieron. Descubre primero qué organizaciones tienen filas vencidas sin registrar (KAN-456) y entra
/// con <see cref="TenantJobRunner"/> solo a esas; cada tanda va en su transacción y una falla no frena a las demás.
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

        await runner.RunAsync(tenantIds, async (services, token) =>
        {
            try
            {
                var expiries = services.GetRequiredService<IInvitationExpiryService>();
                while (!token.IsCancellationRequested)
                {
                    var recorded = await expiries.RecordExpiredAsync(token);
                    if (recorded.IsFailure)
                    {
                        LogFailed(logger, recorded.Error.Code);
                        break;
                    }

                    if (recorded.Value == 0) break;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception exception) { ExceptionLog.Write(logger, nameof(InvitationExpiryJob), exception); }
        }, ct);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Invitation expiry recording failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
