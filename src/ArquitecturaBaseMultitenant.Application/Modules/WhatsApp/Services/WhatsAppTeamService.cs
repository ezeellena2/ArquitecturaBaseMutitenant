using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;
using WhatsAppUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Los equipos de la organización del claim (ADR 0038): cada uno atiende una bandeja; sus integrantes son miembros activos
/// (hasta 200) y el PUT reemplaza la lista. Borrar un equipo lo saca del bot y deja sus conversaciones sin equipo.
/// </summary>
internal sealed class WhatsAppTeamService(WhatsAppTeamWriter writer, WhatsAppTeamResponseBuilder responses,
    IOrganizationUserReader users, IUnitOfWork unitOfWork, IRequestValidator validator, TimeProvider clock,
    ILogger<WhatsAppTeamService> logger, IWhatsAppTeamRepository teams, IConversationAgentReader agents,
    WhatsAppWaitingNoticeTriggerIssuer? waitingNoticeTriggers = null) : IOrganizationWhatsAppTeamService
{
    public Task<Result<PagedResult<WhatsAppTeamResponse>>> ListAsync(WhatsAppTeamListRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppTeamResponse>>(logger, clock, "WhatsAppTeamList", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await responses.ListAsync(platform: false, request, cancellationToken);
        });

    public Task<Result<WhatsAppTeamDetailResponse>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppTeamDetailResponse>(logger, clock, "WhatsAppTeamGet", () =>
            responses.DetailAsync(platform: false, id, cancellationToken));

    public Task<Result<VersionResponse>> AssignAssistantAsync(Guid teamId, Guid? assistantId, uint? version, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "WhatsAppTeamAssignAssistant", async () =>
        {
            if (version is null) return FieldErrors.Validation("version", ValidationTexts.Required);
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<WhatsAppTeam>>(async token =>
            {
                await teams.LockAsync([teamId], token);
                var team = await teams.GetAsync(teamId, version, token);
                if (team is null) return WhatsAppErrors.TeamNotFound;
                if (assistantId is { } id && !(await agents.ReadIdentitiesAsync([id], token)).Any(agent => agent.Id == id && agent.IsActive))
                    return FieldErrors.On(WhatsAppErrors.TeamAssistantUnavailable, "assistantId",
                        WhatsAppTexts.Get(WhatsAppErrors.TeamAssistantUnavailableCode));
                team.AssignAssistant(assistantId);
                return team;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(saved);
        });

    public Task<Result<WhatsAppTeamResponse>> CreateAsync(CreateWhatsAppTeamRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppTeamResponse>(logger, clock, "WhatsAppTeamCreate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (request.Inbox is not { } inbox) return FieldErrors.Validation("inbox", WhatsAppTexts.Get("WhatsApp.Validation.Required"));
            var saved = await SaveAsync(request.NotifyAfterMinutes, ct => writer.CreateAsync(inbox, request, ct), cancellationToken);
            return saved.IsFailure ? saved.Error : await responses.ResponseAsync(platform: false, saved.Value.Id, cancellationToken);
        });

    public Task<Result<WhatsAppTeamResponse>> UpdateAsync(Guid id, UpdateWhatsAppTeamRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppTeamResponse>(logger, clock, "WhatsAppTeamUpdate", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var saved = await SaveAsync(request.NotifyAfterMinutes, ct => writer.UpdateAsync(platform: false, id, request, ct), cancellationToken);
            return saved.IsFailure ? saved.Error : await responses.ResponseAsync(platform: false, id, cancellationToken);
        });

    public Task<Result> DeleteAsync(Guid id, DeleteWhatsAppTeamRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppTeamDelete", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return Result.Failure(invalid);
            var deleted = await unitOfWork.ExecuteInTransactionAsync(ct => writer.DeleteAsync(platform: false, id, request, ct),
                CommitPolicy.OnSuccess, cancellationToken);
            return deleted.IsFailure ? Result.Failure(deleted.Error) : Result.Success();
        });

    public Task<Result<PagedResult<WhatsAppReferenceResponse>>> ListMemberOptionsAsync(WhatsAppTeamMemberOptionListRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<WhatsAppReferenceResponse>>(logger, clock, "WhatsAppTeamMemberOptions", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var page = await users.ListAsync(new ListOrganizationUsersRequest
            {
                Page = request.Page,
                PageSize = request.PageSize,
                Search = request.Search,
                State = OrganizationUserState.Active,
            }, clock.GetUtcNow().UtcDateTime, cancellationToken);
            return page.Map(user => new WhatsAppReferenceResponse(user.MemberId, user.DisplayName));
        });

    private async Task<Result<WhatsAppTeamChange>> SaveAsync(int? notifyAfterMinutes,
        Func<CancellationToken, Task<Result<WhatsAppTeamChange>>> work, CancellationToken ct)
    {
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(async innerCt =>
            {
                var changed = await work(innerCt);
                if (changed.IsSuccess && waitingNoticeTriggers is not null)
                    await waitingNoticeTriggers.ScheduleForTeamAsync(platform: false, changed.Value.Id, notifyAfterMinutes, innerCt);
                return changed;
            }, CommitPolicy.OnSuccess, ct);
        }
        catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == WhatsAppUniqueKeys.TeamName)
        { return WhatsAppErrors.TeamNameTaken; }
    }
}
