using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantChannelLedgerService(AssistantChannelWorkWriter channel, AssistantAgentSimulationWriter preview,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<AssistantChannelLedgerService> logger) : IAssistantChannelLedgerService, IAssistantSpeechLedgerService
{
    public Task<Result<AssistantTurnWork>> AdmitAsync(ConversationTurn turn, AssistantFinancialBinding binding,
        AssistantChannelModel model, AssistantRequestPlace place, CancellationToken ct) =>
        AdmitCoreAsync(AssistantChannelWorkIdentity.From(turn), binding, model, place, ct);

    public Task<Result<AssistantTurnWork>> AdmitAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        AssistantChannelModel model, AssistantRequestPlace place, CancellationToken ct) =>
        AdmitCoreAsync(turn, binding, model, place, ct);

    private Task<Result<AssistantTurnWork>> AdmitCoreAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        AssistantChannelModel model, AssistantRequestPlace place, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantTurnWork>(logger, clock, "AssistantChannelAdmit", () => unitOfWork.ExecuteInTransactionAsync(
            token => channel.AdmitAsync(turn, binding, model, place, token), CommitPolicy.OnSuccess, ct));

    public Task<Result> ExpireAsync(AssistantChannelExpiryRow expired, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantChannelExpire", () => unitOfWork.ExecuteInTransactionAsync(
            token => channel.ExpireAsync(expired, token), CommitPolicy.OnSuccess, ct));

    public Task<Result> BeginAsync(ConversationTurn turn, AssistantFinancialBinding binding, CancellationToken ct) =>
        BeginCoreAsync(AssistantChannelWorkIdentity.From(turn), binding, ct);

    public Task<Result> BeginAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, CancellationToken ct) =>
        BeginCoreAsync(turn, binding, ct);

    private Task<Result> BeginCoreAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantChannelBegin", () => unitOfWork.ExecuteInTransactionAsync(
            token => channel.BeginAsync(turn, binding, token), CommitPolicy.OnSuccess, ct));

    public Task<Result> FinishAsync(ConversationTurn turn, AssistantFinancialBinding binding, AssistantChannelProviderResponse response,
        bool validProposal, CancellationToken ct) =>
        FinishCoreAsync(AssistantChannelWorkIdentity.From(turn), binding, response, validProposal, ct);

    public Task<Result> FinishAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, AssistantChannelProviderResponse response,
        bool validProposal, CancellationToken ct) =>
        FinishCoreAsync(turn, binding, response, validProposal, ct);

    private Task<Result> FinishCoreAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, AssistantChannelProviderResponse response,
        bool validProposal, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantChannelFinish", () => unitOfWork.ExecuteInTransactionAsync(
            token => channel.FinishAsync(turn, binding, response, validProposal, token), CommitPolicy.OnSuccess, ct));

    public Task<Result<AssistantTurnWork>> BeginPreviewAsync(Guid id, ExecutionActor actor, AssistantChannelModel model,
        AssistantRequestPlace place, int dailyLimit, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantTurnWork>(logger, clock, "AssistantPreviewBegin", () => unitOfWork.ExecuteInTransactionAsync(
            token => preview.BeginAsync(id, actor, model, place, dailyLimit, token), CommitPolicy.OnSuccess, ct));

    public Task<Result> FinishPreviewAsync(AssistantTurnWork work, AssistantFinancialBinding binding, AssistantChannelProviderResponse response,
        bool succeeded, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantPreviewFinish", () => unitOfWork.ExecuteInTransactionAsync(
            token => preview.FinishAsync(work, binding, response, succeeded, token), CommitPolicy.OnSuccess, ct));
}
