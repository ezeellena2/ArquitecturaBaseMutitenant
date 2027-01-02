using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

/// <summary>Admite, liquida y recupera llamadas del canal sin repetir consumos ni acciones descartadas.</summary>
internal interface IAssistantChannelLedgerService : IAssistantChannelExpiryService
{
    Task<Result<AssistantTurnWork>> AdmitAsync(ConversationTurn turn, AssistantFinancialBinding binding,
        AssistantChannelModel model, AssistantRequestPlace place, CancellationToken ct);
    Task<Result> BeginAsync(ConversationTurn turn, AssistantFinancialBinding binding, CancellationToken ct);
    Task<Result<string?>> ReplayProposalAsync(ConversationTurn turn, AssistantFinancialBinding binding, string recoveryKey,
        Guid? discardId, CancellationToken ct);
    Task<Result> FinishAsync(ConversationTurn turn, AssistantFinancialBinding binding, AssistantChannelProviderResponse response,
        ConversationProposal? proposal, string? recoveryKey, Guid? discardId, CancellationToken ct);
    Task<Result> BeginAuthoringCallAsync(ConversationTurn turn, AssistantFinancialBinding binding, Guid lease, int sequence, CancellationToken ct);
    Task<Result> SettleAuthoringCallAsync(ConversationTurn turn, AssistantFinancialBinding binding, Guid lease, int sequence,
        AssistantCallUsage? counts, CancellationToken ct);
    Task<Result> FinishAuthoringAsync(ConversationTurn turn, AssistantFinancialBinding binding, Guid lease, bool succeeded, CancellationToken ct);
    Task<Result<AssistantTurnWork>> BeginPreviewAsync(Guid id, ExecutionActor actor, AssistantChannelModel model, AssistantRequestPlace place,
        int dailyLimit, CancellationToken ct);
    Task<Result> FinishPreviewAsync(AssistantTurnWork work, AssistantFinancialBinding binding, AssistantChannelProviderResponse response,
        bool succeeded, CancellationToken ct, bool authoring = false);
}
