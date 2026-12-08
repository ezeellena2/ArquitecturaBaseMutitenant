using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Registra en la auditoría de cada organización activa las invitaciones que vencieron pendientes, una sola vez y con
/// la fecha en que vencieron. Cada organización va en su propio scope, con <see cref="TenantJobRunner"/>, y cada tanda
/// en su transacción. Una organización que falla no frena a las demás.
/// </summary>
internal sealed partial class InvitationExpiryJob(
    TenantJobRunner runner,
    ILogger<InvitationExpiryJob> logger) : IScheduledJob
{
    public static string Id => "invitations.expiry";

    public static string Cron => "15 * * * *";

    public Task RunAsync(CancellationToken ct) => runner.RunActiveBusinessesAsync(async (services, token) =>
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

    [LoggerMessage(Level = LogLevel.Error, Message = "Invitation expiry recording failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
