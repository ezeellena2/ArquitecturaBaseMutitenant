using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Deprecación en Meta de los Flows cuya versión ya no se usa, en fases de una UoW cada una (E17, B9): marca con lo que dice Forms
/// (leído fuera de la UoW), reserva el turno bajo el bloqueo del binding cuando no quedan sesiones abiertas, llama a Meta fuera de toda
/// transacción y guarda el resultado con su turno. Los intentos y sus esperas son del binding. La transacción que lo deja con algo por
/// hacer deja también la señal que lo retoma a esa hora (trabajo 13), y uno en uso no se vuelve a mirar hasta que su formulario cambie.
/// Con el módulo apagado (0069) no marca ni reserva nada: sus Flows se deprecan cuando se vuelve a prender.
/// </summary>
internal sealed partial class WhatsAppFlowDeprecationService(
    IWhatsAppFlowBindingRepository repository,
    IWhatsAppFlowBindingReader bindingReader,
    IWhatsAppFlowSessionReader sessionReader,
    IStructuredFormSource formSource,
    WhatsAppModulePolicy module,
    WhatsAppFlowDeprecationRequester requester,
    WhatsAppFlowDeprecationTriggerIssuer triggers,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<WhatsAppFlowDeprecationService> logger) : IWhatsAppFlowDeprecationService
{
    /// <summary>
    /// La reserva de un turno: más que lo que puede esperar a Meta (<see cref="WhatsAppFlowDeprecationRequester.MetaBudget"/>), así el
    /// resultado se guarda con el turno vigente.
    /// </summary>
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);

    private const int RetirementPage = 200;
    private const int ReserveCandidates = 20;

    public Task<Result<Guid?>> MarkRetiredAsync(Guid? after, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<Guid?>(logger, clock, "MarkWhatsAppFlowsRetired", async () =>
        {
            if (!await module.IsCurrentEnabledAsync(cancellationToken)) return Result.Success<Guid?>(null);
            var page = await ReadOrganizationAsync(after, cancellationToken);
            return await unitOfWork.ExecuteInTransactionAsync<Result<Guid?>>(async ct =>
            {
                if ((await MarkAsync(page, ct)).Marked) await triggers.DueAsync(null, ct);
                return Result.Success(page.Next);
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result> ReviewAsync(CheckWhatsAppFlowDeprecation signal, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "ReviewWhatsAppFlowRetirement", async () =>
        {
            ArgumentNullException.ThrowIfNull(signal);
            if (!await module.IsCurrentEnabledNowAsync(cancellationToken)) return Result.Success();
            var page = signal is { Kind: WhatsAppFlowDeprecationSignal.Form, FormId: { } formId }
                ? await ReadFormAsync(formId, signal.After, cancellationToken)
                : await ReadOrganizationAsync(signal.After, cancellationToken);
            if (page.Rows.Count == 0 && page.Next is null) return Result.Success();

            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var (marked, busy) = await MarkAsync(page, ct);
                // Lo que ya estaba marcado pudo quedarse sin su señal: la versión anterior no las deja, y una cola se puede perder. Si la
                // página va a volver, se dejan esa vez, para no repetirlas.
                var dates = busy ? [] : PendingDates(page.Rows).ToHashSet();
                if (marked) dates.Add(null);
                foreach (var dueUtc in dates) await triggers.DueAsync(dueUtc, ct);

                // Que otra transacción lo tenga tomado no quiere decir que no esté: la página vuelve, y recién después sigue la próxima.
                if (busy) await triggers.RetryPageAsync(signal, ct);
                else if (page.Next is { } next) await triggers.NextPageAsync(signal, next, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result> RequestReviewAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RequestWhatsAppFlowRetirementReview", () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await triggers.OrganizationAsync(ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken));

    public Task<Result<WhatsAppFlowDeprecationWork?>> ReserveAsync(ISet<Guid> seen, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppFlowDeprecationWork?>(logger, clock, "ReserveWhatsAppFlowDeprecation", async () =>
        {
            ArgumentNullException.ThrowIfNull(seen);
            if (!await module.IsCurrentEnabledNowAsync(cancellationToken)) return Result.Success<WhatsAppFlowDeprecationWork?>(null);
            return await unitOfWork.ExecuteInTransactionAsync<Result<WhatsAppFlowDeprecationWork?>>(
                async ct => Result.Success(await ReserveNextAsync(seen, ct)), CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result> ContinueAsync(ISet<Guid> seen, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "ContinueWhatsAppFlowDeprecation", () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            ArgumentNullException.ThrowIfNull(seen);
            if (await repository.HasDeprecationDueAsync(clock.GetUtcNow().UtcDateTime, [.. seen], ct)) await triggers.NextTurnAsync(ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken));

    public Task<Result> DeprecateAsync(WhatsAppFlowDeprecationWork work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return OperationLog.RunAsync(logger, clock, "DeprecateWhatsAppFlow", async () =>
        {
            var outcome = await requester.RequestAsync(work, cancellationToken);
            return await CompleteAsync(work, outcome, cancellationToken);
        });
    }

    public Task<Result> CompleteAsync(
        WhatsAppFlowDeprecationWork work,
        WhatsAppFlowDeprecationOutcome outcome,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return OperationLog.RunAsync(logger, clock, "CompleteWhatsAppFlowDeprecation", () =>
            unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var binding = await repository.GetForUpdateAsync(work.BindingId, ct);
                // La identidad es id, nombre técnico y WABA; el token no entra, así rotarlo en el medio no cambia nada.
                if (binding is null
                    || binding.MetaFlowId != work.MetaFlowId
                    || !string.Equals(binding.WabaId, work.WabaId, StringComparison.Ordinal)
                    || !string.Equals(binding.FlowName, work.FlowName, StringComparison.Ordinal))
                {
                    return WhatsAppErrors.FlowBindingStaleFence;
                }

                var completed = binding.CompleteDeprecation(work.Fence, outcome, clock.GetUtcNow().UtcDateTime);
                if (completed.IsFailure) return completed;

                if (binding.DeprecationNextCheckAtUtc is { } nextUtc) await triggers.DueAsync(nextUtc, ct);
                LogDeprecationCompleted(logger, binding.Id, work.Fence, outcome, binding.DeprecationState);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken));
    }

    /// <summary>Una página de vínculos para revisar, con las versiones que ya no se usan y desde dónde sigue la próxima.</summary>
    private sealed record Page(IReadOnlyList<WhatsAppFlowRetirementCheckRow> Rows, IReadOnlySet<Guid> Retired, Guid? Next);

    // Forms contesta fuera de toda transacción (§Puertos); la marca es definitiva porque una versión retirada no vuelve a usarse.
    private async Task<Page> ReadOrganizationAsync(Guid? after, CancellationToken ct)
    {
        var rows = await bindingReader.ListRetirementPageAsync(after, RetirementPage, ct);
        Guid[] unmarked = [.. rows.Where(row => row.State is null).Select(row => row.VersionId).Distinct()];
        var retired = unmarked.Length == 0 ? [] : await formSource.FilterRetiredAsync(unmarked, ct);
        return new Page(rows, retired.ToHashSet(), rows.Count == RetirementPage ? rows[^1].BindingId : null);
    }

    private async Task<Page> ReadFormAsync(Guid formId, Guid? after, CancellationToken ct)
    {
        var retired = await formSource.ListRetiredVersionsAsync(formId, after, RetirementPage, ct);
        var rows = await bindingReader.ListUnmarkedAsync(retired.VersionIds, ct);
        return new Page(rows, retired.VersionIds.ToHashSet(), retired.Next);
    }

    /// <summary>
    /// Marca lo que ya no se usa y le saca la fecha a lo que sigue en uso, que la dejaba la versión anterior. Dice si marcó algo y si otra
    /// transacción tenía tomado algo por marcar.
    /// </summary>
    private async Task<(bool Marked, bool Busy)> MarkAsync(Page page, CancellationToken ct)
    {
        WhatsAppFlowRetirementCheckRow[] rows = [.. page.Rows.Where(row => row.State is null
            && (page.Retired.Contains(row.VersionId) || row.NextCheckAtUtc is not null))];
        if (rows.Length == 0) return (false, false);

        var bindings = await repository.ListForUpdateAsync([.. rows.Select(row => row.BindingId)], ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var marked = false;
        foreach (var binding in bindings)
        {
            // Otra copia pudo marcarlo entre la lectura y el bloqueo: dejó su propia señal.
            if (binding.DeprecationState is not null) continue;
            if (!page.Retired.Contains(binding.VersionId)) binding.KeepInUse(nowUtc);
            else if (binding.MarkRetired(nowUtc).IsSuccess)
            {
                LogBindingRetired(logger, binding.Id);
                marked = true;
            }
        }

        var taken = bindings.Select(binding => binding.Id).ToHashSet();
        return (marked, rows.Any(row => page.Retired.Contains(row.VersionId) && !taken.Contains(row.BindingId)));
    }

    /// <summary>Cuándo le toca a lo ya marcado; null es enseguida.</summary>
    private IEnumerable<DateTime?> PendingDates(IEnumerable<WhatsAppFlowRetirementCheckRow> rows)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return rows.Where(row => row.State is not null).Select(row => row.NextCheckAtUtc > nowUtc ? row.NextCheckAtUtc : null);
    }

    private async Task<WhatsAppFlowDeprecationWork?> ReserveNextAsync(ISet<Guid> seen, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var candidates = await repository.ListDeprecationDueForUpdateAsync(nowUtc, [.. seen], ReserveCandidates, ct);
        if (candidates.Count == 0)
        {
            if (await repository.HasDeprecationDueAsync(nowUtc, [.. seen], ct)) await triggers.RetryDueAsync(ct);
            return null;
        }

        // Bajo el bloqueo: quien manda una sesión toma el binding FOR SHARE, así que ninguna se crea entre esta lectura y la reserva.
        var open = (await sessionReader.ListOpenSessionsAsync([.. candidates.Select(binding => binding.Id)], nowUtc, ct))
            .ToDictionary(row => row.BindingId, row => row.LastExpiresAtUtc);
        foreach (var binding in candidates)
        {
            seen.Add(binding.Id);
            if (open.TryGetValue(binding.Id, out var lastExpiresAtUtc))
            {
                await HoldAsync(binding, lastExpiresAtUtc, nowUtc, ct);
                continue;
            }

            // Un turno abandonado pasa a «Sin confirmar» al reservar: el que sigue consulta antes de repetir el POST.
            var reserved = binding.ReserveDeprecation(nowUtc, LeaseDuration);
            if (reserved.IsFailure) continue;

            // Si esta copia se cae con el turno tomado, lo retoma la señal de su vencimiento.
            await triggers.DueAsync(binding.DeprecationNextCheckAtUtc, ct);
            LogDeprecationReserved(logger, binding.Id, reserved.Value);
            return new WhatsAppFlowDeprecationWork(
                binding.Id,
                binding.VersionId,
                binding.WabaId,
                binding.MetaFlowId!,
                binding.FlowName,
                reserved.Value,
                // El de una publicación sin confirmar se consulta en cada turno: si sigue en borrador no hay nada que pedir.
                CheckFirst: binding.DeprecationState == WhatsAppFlowDeprecationState.Uncertain
                    || binding.State != WhatsAppFlowBindingState.Published,
                ConfirmedPublished: binding.State == WhatsAppFlowBindingState.Published);
        }

        return null;
    }

    /// <summary>
    /// Alguien todavía lo puede contestar, o ya lo contestó: con un envío vigente espera a su último vencimiento. Si vencieron todos,
    /// falta guardar una respuesta que llegó a tiempo: su fecha vencida queda como está, y no se agenda nada.
    /// </summary>
    private async Task HoldAsync(WhatsAppFlowBinding binding, DateTime lastExpiresAtUtc, DateTime nowUtc, CancellationToken ct)
    {
        _ = binding.ExpireDeprecationLease(nowUtc);
        if (lastExpiresAtUtc > nowUtc && binding.DeferDeprecationCheck(lastExpiresAtUtc, nowUtc).IsSuccess)
            await triggers.DueAsync(lastExpiresAtUtc, ct);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp Flow binding {BindingId} marked retired; its Flow will be deprecated.")]
    private static partial void LogBindingRetired(ILogger logger, Guid bindingId);

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp Flow binding {BindingId} deprecation turn {Fence} reserved.")]
    private static partial void LogDeprecationReserved(ILogger logger, Guid bindingId, long fence);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "WhatsApp Flow binding {BindingId} deprecation turn {Fence} ended {Outcome}; state {State}.")]
    private static partial void LogDeprecationCompleted(ILogger logger, Guid bindingId, long fence, WhatsAppFlowDeprecationOutcome outcome,
        WhatsAppFlowDeprecationState? state);
}
