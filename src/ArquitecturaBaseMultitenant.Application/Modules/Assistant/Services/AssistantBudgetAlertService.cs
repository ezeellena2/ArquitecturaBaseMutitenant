using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Vuelve a mirar los avisos del tope que quedaron sin a quién mandárselos. La señal de un cambio reparte una por cada aviso que puede
/// destrabar, de a páginas; la de un aviso lo toma con su bloqueo y lo manda, lo cierra con su mes o lo deja esperando el próximo cambio.
/// Así el que falla se reintenta solo, sin frenar a los demás ni repetirlos.
/// </summary>
internal sealed class AssistantBudgetAlertService(IAssistantBudgetAlertRepository alerts, AssistantBudgetNotifier notifier,
    ITenantAdminReader owners, IMessageQueue queue, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<AssistantBudgetAlertService> logger) : IAssistantBudgetAlertService
{
    /// <summary>Los avisos que reparte una señal. Si la página sale llena, sigue otra desde el último.</summary>
    internal const int PageSize = 100;

    /// <summary>
    /// Lo que puede seguir atendiendo la versión anterior durante un despliegue. Ella no deja señales, así que lo que cambió por ahí se
    /// mira una vez más cuando ya no queda ninguna de sus copias (ADR 0060).
    /// </summary>
    internal static readonly TimeSpan PreviousVersionMargin = TimeSpan.FromHours(1);

    public Task<Result> ConsumeAsync(RecheckAssistantBudgetAlerts message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RecheckAssistantBudgetAlerts", () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            return message is { Change: AssistantBudgetRecheck.Alert, SubjectId: { } alertId } ? RetryAsync(alertId, ct) : ShareOutAsync(message, ct);
        });

    public Task<Result> RequestRecoveryAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RequestAssistantBudgetRecovery", async () =>
        {
            var all = new RecheckAssistantBudgetAlerts(AssistantBudgetRecheck.All);
            var pending = await alerts.ListPendingAsync(null, null, clock.GetUtcNow().UtcDateTime, null, 1, ct);
            return await unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                if (pending.Count > 0) await queue.SendAsync(all, c);
                await queue.SendAsync(all, PreviousVersionMargin, c);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    private Task<Result> RetryAsync(Guid alertId, CancellationToken ct) => unitOfWork.ExecuteInTransactionAsync(async c =>
    {
        if (await alerts.ClaimAsync(alertId, c) is { } alert) await notifier.EnqueueAsync(alert, c);
        return Result.Success();
    }, CommitPolicy.OnSuccess, ct);

    private async Task<Result> ShareOutAsync(RecheckAssistantBudgetAlerts message, CancellationToken ct)
    {
        var organizationIds = await OrganizationsAsync(message, ct);
        if (organizationIds is { Count: 0 }) return Result.Success();
        AssistantKeyFunding? funding = message.Change switch
        {
            AssistantBudgetRecheck.Account => AssistantKeyFunding.OwnKey,
            AssistantBudgetRecheck.SupportEmail => AssistantKeyFunding.PlatformKey,
            _ => null,
        };
        var page = await alerts.ListPendingAsync(organizationIds, funding, clock.GetUtcNow().UtcDateTime, message.After, PageSize, ct);
        if (page.Count == 0) return Result.Success();
        return await unitOfWork.ExecuteInTransactionAsync(async c =>
        {
            foreach (var alertId in page) await queue.SendAsync(new RecheckAssistantBudgetAlerts(AssistantBudgetRecheck.Alert, alertId), c);
            if (page.Count == PageSize) await queue.SendAsync(message with { After = page[^1] }, c);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
    }

    /// <summary>Las organizaciones cuyos avisos puede destrabar el cambio; null si puede ser cualquiera.</summary>
    private async Task<IReadOnlyCollection<Guid>?> OrganizationsAsync(RecheckAssistantBudgetAlerts message, CancellationToken ct) => message switch
    {
        { Change: AssistantBudgetRecheck.Account, SubjectId: { } userId } => await owners.ListOwnedOpenTenantIdsAsync(userId, ct),
        { Change: AssistantBudgetRecheck.Organization, SubjectId: { } organizationId } =>
            [organizationId, .. await owners.ListOwnedWithEmailManagedByAsync(organizationId, ct)],
        // También un cambio que esta versión no conoce: mirar de más no manda nada dos veces.
        _ => null,
    };
}
