using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;
using WhatsAppUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Fases de una sola UoW cada una para preparar vínculos de Flow por WABA, commitear <c>InFlight</c> antes de cada POST hacia Meta,
/// registrar el resultado de cada paso y aplicar resoluciones manuales sin llamar a Meta (E14, §6.4 y B6).
/// </summary>
internal sealed partial class WhatsAppFlowPublicationService(
    IWhatsAppFlowBindingRepository repository,
    IWhatsAppFlowBindingReader reader,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<WhatsAppFlowPublicationService> logger) : IWhatsAppFlowPublicationService
{
    public Task<Result<IReadOnlyList<WhatsAppFlowBindingRow>>> PrepareAsync(
        Guid publicationId,
        StructuredFormVersion version,
        IReadOnlyList<string> wabaIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(wabaIds);
        return OperationLog.RunAsync<IReadOnlyList<WhatsAppFlowBindingRow>>(logger, clock, "PrepareWhatsAppFlowBindings", async () =>
        {
            var built = WhatsAppFlowBuilder.BuildPublishedProfile(version);
            var flowName = WhatsAppFlowBuilder.BuildFlowName(version.Name, version.Number, publicationId);
            var distinctWabas = wabaIds.Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id.Trim())
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();

            try
            {
                await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    var nowUtc = clock.GetUtcNow().UtcDateTime;
                    foreach (var wabaId in distinctWabas)
                    {
                        var existing = await repository.GetByVersionAndWabaForUpdateAsync(version.VersionId, wabaId, ct);
                        if (existing is not null) continue;

                        var created = WhatsAppFlowBinding.Create(
                            publicationId,
                            version.VersionId,
                            wabaId,
                            flowName,
                            built.Profile,
                            built.FlowJsonHash,
                            built.FieldMapJson,
                            nowUtc);
                        repository.Add(created);
                    }

                    return Result.Success();
                }, CommitPolicy.OnSuccess, cancellationToken);
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == WhatsAppUniqueKeys.FlowBindingVersionWaba)
            {
                // Otra ejecución concurrente ya insertó la fila para la misma versión y WABA: la lectura siguiente la recoge.
            }

            var rows = await reader.ListByPublicationAsync(publicationId, cancellationToken);
            return Result.Success(rows);
        });
    }

    public Task<Result> BeginStepAsync(Guid bindingId, WhatsAppFlowPublicationStep step, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "BeginWhatsAppFlowStep", () =>
            unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var binding = await repository.GetForUpdateAsync(bindingId, ct);
                if (binding is null) return Error.NotFound("WhatsApp.Flow.BindingNotFound", "Flow binding not found.");

                var nowUtc = clock.GetUtcNow().UtcDateTime;
                var begun = binding.BeginStep(step, nowUtc);
                if (begun.IsFailure) return begun;

                LogStepInFlight(logger, binding.PublicationId, binding.Id, step);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken));

    public Task<Result> CompleteStepAsync(Guid bindingId, WhatsAppFlowStepCompletion completion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(completion);
        return OperationLog.RunAsync(logger, clock, "CompleteWhatsAppFlowStep", async () =>
        {
            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    var binding = await repository.GetForUpdateAsync(bindingId, ct);
                    if (binding is null) return Error.NotFound("WhatsApp.Flow.BindingNotFound", "Flow binding not found.");

                    var nowUtc = clock.GetUtcNow().UtcDateTime;
                    if (!string.IsNullOrWhiteSpace(completion.MetaFlowId))
                    {
                        binding.RecordMetaFlowId(completion.MetaFlowId, nowUtc);
                    }

                    switch (completion.NextState)
                    {
                        case WhatsAppFlowBindingState.Published:
                            binding.MarkPublished(nowUtc);
                            LogBindingPublished(logger, binding.PublicationId, binding.Id);
                            break;

                        case WhatsAppFlowBindingState.Accepted:
                            binding.AdvanceTo(completion.NextStep ?? completion.Step, nowUtc);
                            break;

                        case WhatsAppFlowBindingState.Uncertain:
                            binding.MarkUncertain(completion.Step, completion.ErrorCode, nowUtc);
                            LogBindingUncertain(logger, binding.PublicationId, binding.Id, completion.Step);
                            break;

                        default:
                            binding.MarkFailed(completion.Step, completion.ErrorCode, nowUtc);
                            LogBindingFailed(logger, binding.PublicationId, binding.Id, completion.Step, completion.ErrorCode ?? "none");
                            break;
                    }

                    return Result.Success();
                }, CommitPolicy.OnSuccess, cancellationToken);
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == WhatsAppUniqueKeys.FlowBindingMetaFlowId)
            {
                return Error.Conflict(WhatsAppErrors.FlowProviderRejectedCode, "Duplicate Meta Flow identifier.");
            }
        });
    }

    public Task<Result> ResolveAsync(Guid publicationId, bool published, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "ResolveWhatsAppFlowBindings", () =>
            unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var bindings = await repository.ListByPublicationForUpdateAsync(publicationId, ct);
                var nowUtc = clock.GetUtcNow().UtcDateTime;

                foreach (var binding in bindings)
                {
                    if (binding.State == WhatsAppFlowBindingState.Published) continue;
                    if (published)
                    {
                        binding.MarkPublished(nowUtc);
                    }
                    else if (binding.State != WhatsAppFlowBindingState.Failed)
                    {
                        binding.MarkFailed(binding.Step, binding.ErrorCode, nowUtc);
                    }
                }

                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken));

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp Flow publication {PublicationId} binding {BindingId} step {Step} marked InFlight.")]
    private static partial void LogStepInFlight(ILogger logger, Guid publicationId, Guid bindingId, WhatsAppFlowPublicationStep step);

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp Flow publication {PublicationId} binding {BindingId} published.")]
    private static partial void LogBindingPublished(ILogger logger, Guid publicationId, Guid bindingId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp Flow publication {PublicationId} binding {BindingId} step {Step} ended uncertain.")]
    private static partial void LogBindingUncertain(ILogger logger, Guid publicationId, Guid bindingId, WhatsAppFlowPublicationStep step);

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp Flow publication {PublicationId} binding {BindingId} step {Step} failed: {ErrorCode}.")]
    private static partial void LogBindingFailed(ILogger logger, Guid publicationId, Guid bindingId, WhatsAppFlowPublicationStep step, string errorCode);
}
