using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;
using WhatsAppUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Los equipos de operadores de Plataforma (ADR 0038, precisión del 03/10): sin bandeja, globales y con su evento de
/// seguridad en la misma transacción. Borrar uno lo saca del bot y deja sus consultas sin equipo.
/// </summary>
internal sealed class PlatformWhatsAppTeamService(WhatsAppTeamWriter writer, WhatsAppTeamResponseBuilder responses,
    PlatformWhatsAppOperatorResolver operators, PlatformWhatsAppAuditWriter audit, IUnitOfWork unitOfWork,
    IRequestValidator validator, TimeProvider clock, ILogger<PlatformWhatsAppTeamService> logger,
    WhatsAppWaitingNoticeTriggerIssuer? waitingNoticeTriggers = null) : IPlatformWhatsAppTeamService
{
    public Task<Result<PagedResult<WhatsAppTeamResponse>>> ListAsync(WhatsAppTeamListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppTeamResponse>>(logger, clock, "PlatformWhatsAppTeamList", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await responses.ListAsync(platform: true, request, cancellationToken);
        });

    public Task<Result<WhatsAppTeamDetailResponse>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppTeamDetailResponse>(logger, clock, "PlatformWhatsAppTeamGet", () =>
            responses.DetailAsync(platform: true, id, cancellationToken));

    public Task<Result<WhatsAppTeamResponse>> CreateAsync(CreateWhatsAppTeamRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppTeamResponse>(logger, clock, "PlatformWhatsAppTeamCreate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var saved = await SaveAsync("WhatsApp platform team created", request.NotifyAfterMinutes,
                ct => writer.CreateAsync(null, request, ct), cancellationToken);
            return saved.IsFailure ? saved.Error : await responses.ResponseAsync(platform: true, saved.Value.Id, cancellationToken);
        });

    public Task<Result<WhatsAppTeamResponse>> UpdateAsync(Guid id, UpdateWhatsAppTeamRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppTeamResponse>(logger, clock, "PlatformWhatsAppTeamUpdate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var saved = await SaveAsync("WhatsApp platform team changed", request.NotifyAfterMinutes,
                ct => writer.UpdateAsync(platform: true, id, request, ct), cancellationToken);
            return saved.IsFailure ? saved.Error : await responses.ResponseAsync(platform: true, id, cancellationToken);
        });

    public Task<Result> DeleteAsync(Guid id, DeleteWhatsAppTeamRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "PlatformWhatsAppTeamDelete", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return Result.Failure(invalid);
            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var deleted = await writer.DeleteAsync(platform: true, id, request, ct);
                if (deleted.IsFailure) return Result.Failure(deleted.Error);
                Record("WhatsApp platform team deleted", deleted.Value.Before, deleted.Value.After);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<PagedResult<WhatsAppReferenceResponse>>> ListMemberOptionsAsync(WhatsAppTeamMemberOptionListRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppReferenceResponse>>(logger, clock, "PlatformWhatsAppTeamMemberOptions", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await operators.ListOptionsAsync(request, cancellationToken);
        });

    private void Record(string reason, int? before, int? after)
    {
        var changes = new SecurityEventChanges();
        changes.AddCount("whatsappTeamMembers", before, after);
        audit.Record(reason, changes);
    }

    private async Task<Result<WhatsAppTeamChange>> SaveAsync(string reason, int? notifyAfterMinutes,
        Func<CancellationToken, Task<Result<WhatsAppTeamChange>>> work, CancellationToken ct)
    {
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(async innerCt =>
            {
                var changed = await work(innerCt);
                if (changed.IsSuccess)
                {
                    Record(reason, changed.Value.Before, changed.Value.After);
                    if (waitingNoticeTriggers is not null)
                        await waitingNoticeTriggers.ScheduleForTeamAsync(platform: true, changed.Value.Id, notifyAfterMinutes, innerCt);
                }
                return changed;
            }, CommitPolicy.OnSuccess, ct);
        }
        catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == WhatsAppUniqueKeys.PlatformTeamName)
        { return WhatsAppErrors.TeamNameTaken; }
    }
}
