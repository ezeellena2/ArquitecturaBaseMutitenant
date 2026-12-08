using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// ADR 0062, 0076 §5 y 0077 §2 (KAN-456): una vez por día borra las invitaciones cerradas vencidas de plazo de cada
/// organización, también de una suspendida o cerrada, descubriendo antes cuáles tienen filas elegibles y entrando una por
/// vez en su propio alcance con <see cref="TenantJobRunner"/>. Cada lote va en su transacción y una falla no frena a las demás.
/// </summary>
internal sealed partial class InvitationRetentionJob(
    IServiceScopeFactory scopes,
    TenantJobRunner runner,
    ILogger<InvitationRetentionJob> logger) : IScheduledJob
{
    public static string Id => "invitations.retention";

    public static string Cron => "20 3 * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> tenantIds;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            var discovered = await discovery.ServiceProvider
                .GetRequiredService<IInvitationRetentionService>()
                .ListOrganizationsWithExpiredClosedAsync(ct);
            if (discovered.IsFailure)
            {
                LogFailed(logger, discovered.Error.Code);
                return;
            }

            tenantIds = discovered.Value;
        }

        await runner.RunAsync(tenantIds, PurgeOrganizationAsync, ct);
    }

    /// <summary>Las de la organización del scope, lote por lote hasta recorrerlas todas.</summary>
    internal async Task PurgeOrganizationAsync(IServiceProvider services, CancellationToken ct)
    {
        try
        {
            var retention = services.GetRequiredService<IInvitationRetentionService>();
            var total = 0;
            RetentionCursor? after = null;
            do
            {
                var batch = await retention.PurgeClosedAsync(after, ct);
                if (batch.IsFailure)
                {
                    LogFailed(logger, batch.Error.Code);
                    break;
                }

                total += batch.Value.Removed;
                after = batch.Value.Next;
            }
            while (after is not null && !ct.IsCancellationRequested);
            if (total > 0) LogRemoved(logger, total);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception exception) { ExceptionLog.Write(logger, nameof(InvitationRetentionJob), exception); }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Invitation retention removed {Count} closed invitations")]
    private static partial void LogRemoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Invitation retention failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
