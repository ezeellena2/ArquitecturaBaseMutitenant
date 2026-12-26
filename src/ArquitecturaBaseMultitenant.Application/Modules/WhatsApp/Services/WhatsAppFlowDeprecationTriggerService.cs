using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Consume las señales del retiro de Flows (<see cref="CheckWhatsAppFlowDeprecation"/>, KAN-440 y trabajo 13): marca las versiones que ya
/// no se usan, procesa las vencidas por tramos y, desde Plataforma, reparte una por organización con algo abierto. Un paso que falla
/// vuelve a la cola: repetirlo no repite un retiro, porque cada turno se reserva y se cierra con su número.
/// </summary>
internal sealed class WhatsAppFlowDeprecationTriggerService(
    IWhatsAppFlowDeprecationService deprecation,
    IWhatsAppFlowBindingReader bindings,
    WhatsAppModulePolicy module,
    WhatsAppFlowDeprecationTriggerIssuer triggers,
    ITenantScope organizations,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<WhatsAppFlowDeprecationTriggerService> logger) : IWhatsAppFlowDeprecationTriggerService
{
    /// <summary>
    /// Lo que puede seguir atendiendo la versión anterior durante un despliegue. Ella no deja señales, así que lo que quedó por ahí se
    /// mira una vez más cuando ya no queda ninguna de sus copias (ADR 0060).
    /// </summary>
    internal static readonly TimeSpan PreviousVersionMargin = TimeSpan.FromHours(1);

    private const int MaxDeprecationsPerRun = 20;
    private const int OrganizationsPerPage = 100;
    private static readonly TimeSpan OrganizationBudget = TimeSpan.FromMinutes(1);

    public Task<Result> ConsumeAsync(CheckWhatsAppFlowDeprecation message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "CheckWhatsAppFlowDeprecation", () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            return message switch
            {
                { TenantId: null } => ShareOutAsync(cancellationToken),
                { Kind: WhatsAppFlowDeprecationSignal.Due, DueUtc: { } dueUtc } when dueUtc > clock.GetUtcNow().UtcDateTime =>
                    SendAsync(ct => triggers.DeferAsync(dueUtc, ct), cancellationToken),
                { Kind: WhatsAppFlowDeprecationSignal.Due } => DeprecateDueAsync(cancellationToken),
                // También una señal que esta versión no conoce: mirar la organización de más no retira nada de más.
                _ => deprecation.ReviewAsync(message, cancellationToken),
            };
        });

    public Task<Result> RequestRecoveryAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RequestWhatsAppFlowRetirementRecovery", async () =>
        {
            var later = await SendAsync(ct => triggers.PlatformAsync(PreviousVersionMargin, ct), cancellationToken);
            // Lo de ahora lo reparte esta copia: una señal de Plataforma le puede tocar a una de la versión anterior, que no la sabe leer.
            return later.IsFailure ? later : await ShareOutAsync(cancellationToken);
        });

    private async Task<Result> DeprecateDueAsync(CancellationToken ct)
    {
        var started = clock.GetTimestamp();
        var seen = new HashSet<Guid>();
        for (var asked = 0; asked < MaxDeprecationsPerRun && clock.GetElapsedTime(started) < OrganizationBudget;)
        {
            var looked = seen.Count;
            var reserved = await deprecation.ReserveAsync(seen, ct);
            if (reserved.IsFailure) return reserved.Error;
            if (reserved.Value is not { } work)
            {
                // Sin nada nuevo que mirar se terminó. Si solo encontró vínculos que esperan, puede haber más detrás de ellos.
                if (seen.Count == looked) return Result.Success();
                continue;
            }

            asked++;
            var deprecated = await deprecation.DeprecateAsync(work, ct);
            // El vínculo ya es de otro turno, que guarda su propio resultado.
            if (deprecated.IsFailure && deprecated.Error != WhatsAppErrors.FlowBindingStaleFence) return deprecated;
        }

        return await deprecation.ContinueAsync(seen, ct);
    }

    /// <summary>Le deja a cada organización con algo abierto su señal, en el alcance de cada una y sin una transacción que las junte.</summary>
    private async Task<Result> ShareOutAsync(CancellationToken ct)
    {
        for (Guid? after = null; ;)
        {
            var page = await bindings.ListOrganizationsWithOpenDeprecationAsync(after, OrganizationsPerPage, ct);
            foreach (var organizationId in page)
            {
                // Con el módulo apagado no hay nada que hacer: lo retoma la señal que deja prenderlo.
                if (!await module.IsEnabledAsync(organizationId, ct)) continue;
                using var organization = organizations.Enter(organizationId);
                var requested = await deprecation.RequestReviewAsync(ct);
                if (requested.IsFailure) return requested;
            }

            if (page.Count < OrganizationsPerPage) return Result.Success();
            after = page[^1];
        }
    }

    private Task<Result> SendAsync(Func<CancellationToken, Task> send, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await send(ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken);
}
