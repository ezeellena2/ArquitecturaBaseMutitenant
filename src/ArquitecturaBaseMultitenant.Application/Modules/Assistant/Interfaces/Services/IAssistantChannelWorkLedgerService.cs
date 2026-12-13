using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

internal interface IAssistantChannelWorkLedgerService
{
    Task<Result<AssistantTurnWork>> AdmitAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        AssistantChannelModel model, AssistantRequestPlace place, CancellationToken ct);
    Task<Result> BeginAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, CancellationToken ct);
    Task<Result> FinishAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        AssistantChannelProviderResponse response, bool succeeded, CancellationToken ct);
    Task<Result<string?>> ReplayDocumentAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding, CancellationToken ct);
    Task<Result> FinishDocumentAsync(AssistantChannelWorkIdentity turn, AssistantFinancialBinding binding,
        AssistantChannelProviderResponse response, string? validatedResult, CancellationToken ct);
}
