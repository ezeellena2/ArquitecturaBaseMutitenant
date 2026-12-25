using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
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
/// transacción con el token de un número de esa WABA y guarda el resultado con su turno. Los intentos y sus esperas son del binding.
/// Con el módulo apagado (0069) no marca ni reserva nada: sus Flows se deprecan cuando se vuelve a prender.
/// </summary>
internal sealed partial class WhatsAppFlowDeprecationService(
    IWhatsAppFlowBindingRepository repository,
    IWhatsAppFlowBindingReader bindingReader,
    IWhatsAppFlowSessionReader sessionReader,
    IStructuredFormSource formSource,
    IWhatsAppChannelReader channels,
    IWhatsAppTokenProtector protector,
    IWhatsAppFlowClient client,
    WhatsAppModulePolicy module,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<WhatsAppFlowDeprecationService> logger) : IWhatsAppFlowDeprecationService
{
    /// <summary>Cuánto espera un binding que Forms todavía usa para volver a preguntar.</summary>
    public static readonly TimeSpan InUseRecheck = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Cuánto espera un binding cuyas sesiones ya vencieron pero tienen una respuesta recibida a tiempo sin capturar: el último vencimiento
    /// ya pasó, así que se mira de nuevo a este plazo.
    /// </summary>
    public static readonly TimeSpan CaptureRecheck = TimeSpan.FromMinutes(5);

    /// <summary>
    /// La reserva de un turno: más que la consulta, el POST y la consulta de un 4xx, de 30 segundos cada uno, así el resultado se guarda
    /// con el turno vigente.
    /// </summary>
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Lo que puede esperar un turno a Meta, con la consulta, el pedido y el listado de una cuenta grande: menos que su reserva, así
    /// lo que no contestó a tiempo se guarda «Sin confirmar» con el turno vigente.
    /// </summary>
    public static readonly TimeSpan MetaBudget = TimeSpan.FromSeconds(150);

    private const int RetirementBatch = 200;
    private const int ReserveCandidates = 20;

    public Task<Result> MarkRetiredAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "MarkWhatsAppFlowsRetired", () =>
            MarkRetiredCoreAsync(includeDeferred: false, cancellationToken));

    public Task<Result> MarkRetiredAsync(bool includeDeferred, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "MarkWhatsAppFlowsRetired", () =>
            MarkRetiredCoreAsync(includeDeferred, cancellationToken));

    private async Task<Result> MarkRetiredCoreAsync(bool includeDeferred, CancellationToken cancellationToken)
    {
        if (!await module.IsCurrentEnabledAsync(cancellationToken)) return Result.Success();
        var due = await bindingReader.ListRetirementCheckDueAsync(
            clock.GetUtcNow().UtcDateTime,
            RetirementBatch,
            includeDeferred,
            cancellationToken);
        if (due.Count == 0) return Result.Success();

        // Forms contesta fuera de toda transacción (§Puertos); la marca es definitiva porque una versión retirada no vuelve a usarse.
        var retired = (await formSource.FilterRetiredAsync([.. due.Select(row => row.VersionId).Distinct()], cancellationToken))
            .ToHashSet();

        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var bindings = await repository.ListForUpdateAsync([.. due.Select(row => row.BindingId)], ct);
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            foreach (var binding in bindings)
            {
                // Otra copia pudo marcarlo o despublicarlo entre la lectura y el bloqueo: el binding lo rechaza o no cambia nada.
                if (binding.DeprecationState is not null) continue;
                if (retired.Contains(binding.VersionId))
                {
                    if (binding.MarkRetired(nowUtc).IsSuccess) LogBindingRetired(logger, binding.Id);
                }
                else
                {
                    _ = binding.DeferDeprecationCheck(nowUtc.Add(InUseRecheck), nowUtc);
                }
            }

            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken);
    }

    public Task<Result<WhatsAppFlowDeprecationWork?>> ReserveAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppFlowDeprecationWork?>(logger, clock, "ReserveWhatsAppFlowDeprecation", async () =>
        {
            if (!await module.IsCurrentEnabledAsync(cancellationToken)) return Result.Success<WhatsAppFlowDeprecationWork?>(null);
            return await unitOfWork.ExecuteInTransactionAsync<Result<WhatsAppFlowDeprecationWork?>>(async ct =>
            {
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                var candidates = await repository.ListDeprecationDueForUpdateAsync(nowUtc, ReserveCandidates, ct);
                if (candidates.Count == 0) return Result.Success<WhatsAppFlowDeprecationWork?>(null);

                // Bajo el bloqueo: quien manda una sesión toma el binding FOR SHARE, así que ninguna se crea entre esta lectura y la reserva.
                var open = (await sessionReader.ListOpenSessionsAsync([.. candidates.Select(binding => binding.Id)], nowUtc, ct))
                    .ToDictionary(row => row.BindingId, row => row.LastExpiresAtUtc);

                foreach (var binding in candidates)
                {
                    if (open.TryGetValue(binding.Id, out var lastExpiresAtUtc))
                    {
                        _ = binding.ExpireDeprecationLease(nowUtc);
                        var nextCheckAtUtc = lastExpiresAtUtc > nowUtc ? lastExpiresAtUtc : nowUtc.Add(CaptureRecheck);
                        _ = binding.DeferDeprecationCheck(nextCheckAtUtc, nowUtc);
                        continue;
                    }

                    // Un turno abandonado pasa a «Sin confirmar» al reservar: el que sigue consulta antes de repetir el POST.
                    var reserved = binding.ReserveDeprecation(nowUtc, LeaseDuration);
                    if (reserved.IsFailure) continue;

                    LogDeprecationReserved(logger, binding.Id, reserved.Value);
                    return Result.Success<WhatsAppFlowDeprecationWork?>(new WhatsAppFlowDeprecationWork(
                        binding.Id,
                        binding.VersionId,
                        binding.WabaId,
                        binding.MetaFlowId!,
                        binding.FlowName,
                        reserved.Value,
                        // El de una publicación sin confirmar se consulta en cada turno: si sigue en borrador no hay nada que pedir.
                        CheckFirst: binding.DeprecationState == WhatsAppFlowDeprecationState.Uncertain
                            || binding.State != WhatsAppFlowBindingState.Published,
                        ConfirmedPublished: binding.State == WhatsAppFlowBindingState.Published));
                }

                return Result.Success<WhatsAppFlowDeprecationWork?>(null);
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result> DeprecateAsync(WhatsAppFlowDeprecationWork work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return OperationLog.RunAsync(logger, clock, "DeprecateWhatsAppFlow", async () =>
        {
            var outcome = await CallMetaAsync(work, cancellationToken);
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

                LogDeprecationCompleted(logger, binding.Id, work.Fence, outcome, binding.DeprecationState);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken));
    }

    private async Task<WhatsAppFlowDeprecationOutcome> CallMetaAsync(WhatsAppFlowDeprecationWork work, CancellationToken ct)
    {
        var token = await ResolveTokenAsync(work.WabaId, ct);
        if (token is null)
        {
            LogNoTokenForWaba(logger, work.BindingId);
            return WhatsAppFlowDeprecationOutcome.Rejected;
        }

        using var timeout = new CancellationTokenSource(MetaBudget, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            // Lo incierto nunca se repite a ciegas: se consulta por id, nombre y WABA, y solo un Flow todavía publicado se vuelve a pedir.
            var check = work.CheckFirst
                ? await client.CheckDeprecationAsync(work.WabaId, work.MetaFlowId, work.FlowName, token, linked.Token)
                : WhatsAppFlowDeprecationCheck.Published;
            return check switch
            {
                WhatsAppFlowDeprecationCheck.Published =>
                    await client.DeprecateAsync(work.WabaId, work.MetaFlowId, work.FlowName, token, linked.Token),
                WhatsAppFlowDeprecationCheck.Deprecated or WhatsAppFlowDeprecationCheck.Missing => WhatsAppFlowDeprecationOutcome.Deprecated,
                // El de una publicación que falló o se descartó sin saber si salió: en borrador nadie lo puede abrir, no hay nada que
                // retirar. Uno que se confirmó publicado no vuelve a borrador: eso es otro Flow, un rechazo.
                WhatsAppFlowDeprecationCheck.Draft when !work.ConfirmedPublished => WhatsAppFlowDeprecationOutcome.Deprecated,
                WhatsAppFlowDeprecationCheck.Uncertain => WhatsAppFlowDeprecationOutcome.Uncertain,
                _ => WhatsAppFlowDeprecationOutcome.Rejected,
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return WhatsAppFlowDeprecationOutcome.Uncertain;
        }
    }

    // El token de un número de esa WABA: el primero que se puede abrir, entre los conectados primero. Un token ilegible, o el de un
    // número que pide reconectarse, no frena la deprecación si otro número de la misma cuenta tiene uno bueno.
    private async Task<string?> ResolveTokenAsync(string wabaId, CancellationToken ct)
    {
        foreach (var number in await channels.ListAccountNumbersAsync(wabaId, ct))
        {
            if (protector.TryUnprotect(number.ChannelId, number.EncryptedToken) is { Length: > 0 } token) return token;
        }

        return null;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp Flow binding {BindingId} marked retired; its Flow will be deprecated.")]
    private static partial void LogBindingRetired(ILogger logger, Guid bindingId);

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp Flow binding {BindingId} deprecation turn {Fence} reserved.")]
    private static partial void LogDeprecationReserved(ILogger logger, Guid bindingId, long fence);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "WhatsApp Flow binding {BindingId} deprecation turn {Fence} ended {Outcome}; state {State}.")]
    private static partial void LogDeprecationCompleted(ILogger logger, Guid bindingId, long fence, WhatsAppFlowDeprecationOutcome outcome,
        WhatsAppFlowDeprecationState? state);

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp Flow binding {BindingId} has no number with a readable token in its account.")]
    private static partial void LogNoTokenForWaba(ILogger logger, Guid bindingId);
}
