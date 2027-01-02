using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>
/// Cierra cada reserva en un ámbito propio de la organización de origen. Solo lee el costo en la cuenta de Plataforma:
/// nunca vuelve a clasificar ni a enviar el pedido, y una falla no frena a las demás.
/// </summary>
internal sealed class HelpdeskClassificationSettlementRunner(HelpdeskClassificationPendingReader pending, TenantJobRunner runner,
    ILogger<HelpdeskClassificationSettlementRunner> logger) : IHelpdeskClassificationSettlement
{
    private const int PageSize = 50;
    // Con la cuenta caída o la clave revocada, no insistir con cada reserva. La próxima pasada las retoma.
    private const int MaxUnresolvedInARow = 20;

    public async Task<int> RunAsync(CancellationToken ct)
    {
        var failures = 0;
        var unresolved = 0;
        (DateOnly, Guid)? cursor = null;
        do
        {
            var (items, next) = await pending.PageAsync(cursor, PageSize, ct);
            foreach (var target in items)
            {
                ct.ThrowIfCancellationRequested();
                var settled = await SettleAsync(target, ct);
                if (settled == false) failures++;
                unresolved = settled == true ? 0 : unresolved + 1;
                if (unresolved == MaxUnresolvedInARow) return failures;
            }

            cursor = next;
        } while (cursor is not null);

        return failures;
    }

    // Null si el costo todavía no está disponible.
    private async Task<bool?> SettleAsync(HelpdeskTicketTarget target, CancellationToken ct)
    {
        try
        {
            return await runner.RunInScopeAsync(target.OrganizationId, (services, token) =>
                services.GetRequiredService<IHelpdeskClassificationSettlementStep>().ExecuteAsync(target, token), ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            ExceptionLog.Write(logger, nameof(HelpdeskClassificationSettlementRunner), exception);
            return false;
        }
    }
}
