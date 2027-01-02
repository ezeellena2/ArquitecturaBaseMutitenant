using System.Text.Json;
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

/// <summary>Coordina la liquidación del canal y sus recibos en la misma transacción.</summary>
internal sealed class AssistantChannelLedgerService(AssistantChannelWorkWriter channel, AssistantAgentSimulationWriter preview,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<AssistantChannelLedgerService> logger) : IAssistantChannelLedgerService, IAssistantChannelWorkLedgerService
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

    public Task<Result> BeginAuthoringCallAsync(ConversationTurn turn, AssistantFinancialBinding binding, Guid lease, int sequence,
        CancellationToken ct) => OperationLog.RunAsync(logger, clock, "AssistantChannelBeginAuthoring", () => unitOfWork.ExecuteInTransactionAsync(
            token => channel.BeginAuthoringCallAsync(AssistantChannelWorkIdentity.From(turn), binding, lease, sequence, token),
            CommitPolicy.OnSuccess, ct));

    public Task<Result> SettleAuthoringCallAsync(ConversationTurn turn, AssistantFinancialBinding binding, Guid lease, int sequence,
        AssistantCallUsage? counts, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantChannelSettleAuthoring", () => unitOfWork.ExecuteInTransactionAsync(
            token => channel.SettleAuthoringCallAsync(AssistantChannelWorkIdentity.From(turn), binding, lease, sequence, counts, token),
            CommitPolicy.OnSuccess, ct));

    public Task<Result> FinishAuthoringAsync(ConversationTurn turn, AssistantFinancialBinding binding, Guid lease, bool succeeded,
        CancellationToken ct) => OperationLog.RunAsync(logger, clock, "AssistantChannelFinishAuthoring", () => unitOfWork.ExecuteInTransactionAsync(
            token => channel.FinishAuthoringAsync(AssistantChannelWorkIdentity.From(turn), binding, lease, succeeded, token),
            CommitPolicy.OnSuccess, ct));

    public Task<Result<string?>> ReplayProposalAsync(ConversationTurn turn, AssistantFinancialBinding binding, string recoveryKey,
        Guid? discardId, CancellationToken ct) =>
        OperationLog.RunAsync<string?>(logger, clock, "AssistantChannelReplayProposal", () =>
            channel.ReplayResultAsync(AssistantChannelWorkIdentity.From(turn), binding, ct, recoveryKey, discardId));

    public Task<Result> FinishAsync(ConversationTurn turn, AssistantFinancialBinding binding, AssistantChannelProviderResponse response,
        ConversationProposal? proposal, string? recoveryKey, Guid? discardId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantChannelFinish", () =>
        {
            // El lector anterior sigue encontrando un Ignore válido bajo la clave de contexto original.
            if (discardId is not null) proposal = AssistantChannelProposalPolicy.Ignore;
            var receipt = recoveryKey is not null && proposal is not null
                ? JsonSerializer.Serialize(proposal, AssistantChannelTurnBuilder.Json) : null;
            return unitOfWork.ExecuteInTransactionAsync(token => channel.FinishAsync(AssistantChannelWorkIdentity.From(turn),
                binding, response, proposal is not null, token, receipt, recoveryKey, discardId), CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> FinishAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        AssistantChannelProviderResponse response, bool succeeded, CancellationToken ct) =>
        FinishCoreAsync(turn, binding, response, succeeded, ct);

    public Task<Result<string?>> ReplayDocumentAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, CancellationToken ct) =>
        OperationLog.RunAsync<string?>(logger, clock, "AssistantChannelReplayDocument", () => channel.ReplayResultAsync(turn, binding, ct));

    public Task<Result> FinishDocumentAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, AssistantChannelProviderResponse response,
        string? validatedResult, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantChannelFinishDocument", () => unitOfWork.ExecuteInTransactionAsync(
            token => channel.FinishAsync(turn, binding, response, validatedResult is not null, token, validatedResult), CommitPolicy.OnSuccess, ct));

    private Task<Result> FinishCoreAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, AssistantChannelProviderResponse response,
        bool validProposal, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantChannelFinish", () => unitOfWork.ExecuteInTransactionAsync(
            token => channel.FinishAsync(turn, binding, response, validProposal, token), CommitPolicy.OnSuccess, ct));

    public Task<Result<AssistantTurnWork>> BeginPreviewAsync(Guid id, ExecutionActor actor, AssistantChannelModel model,
        AssistantRequestPlace place, int dailyLimit, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantTurnWork>(logger, clock, "AssistantPreviewBegin", () => unitOfWork.ExecuteInTransactionAsync(
            token => preview.BeginAsync(id, actor, model, place, dailyLimit, token), CommitPolicy.OnSuccess, ct));

    public Task<Result> FinishPreviewAsync(AssistantTurnWork work, AssistantFinancialBinding binding, AssistantChannelProviderResponse response,
        bool succeeded, CancellationToken ct, bool authoring = false) =>
        OperationLog.RunAsync(logger, clock, "AssistantPreviewFinish", () => unitOfWork.ExecuteInTransactionAsync(
            token => preview.FinishAsync(work, binding, response, succeeded, token, authoring), CommitPolicy.OnSuccess, ct));
}
