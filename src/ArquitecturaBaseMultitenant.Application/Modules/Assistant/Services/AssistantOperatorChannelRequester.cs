using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>La invocación de una propuesta del operador, con el mismo cupo de las pruebas del canal.</summary>
internal sealed class AssistantOperatorChannelRequester(IAssistantChannelProvider provider, IAssistantChannelAuthoringProvider authoring,
    IAssistantChannelLedgerService ledger,
    IAssistantSettingsService settings, IOptions<AssistantOptions> options, TimeProvider clock)
{
    private static readonly AssistantCallUsage NothingSent = new(0, 0, 0, 0, 0, 0, 0, true);

    internal async Task<Result<T>> ExecuteAsync<T>(Guid id, ExecutionActor actor, AssistantChannelModel model,
        AssistantRequestPlace place, IReadOnlyList<ChatMessage> messages, Func<string?, T?> parse, CancellationToken ct,
        Func<CancellationToken, Task<bool>>? isCurrent = null) where T : class
    {
        var fits = model.OffersAuthoring ? authoring.Fits(model.Binding, messages, []) : provider.Fits(model.Binding, messages);
        if (!fits) return AssistantErrors.ProviderContextTooLarge;
        var opened = model.OffersAuthoring ? await authoring.OpenAuthoringAsync(model.Binding, ct) : await provider.OpenAsync(model.Binding, ct);
        if (opened.IsFailure)
        {
            await settings.RecordProviderOutcomeAsync(model.Binding.Mode, opened.Error.Code, model.Version, ct);
            return AssistantErrors.ProviderUnavailable;
        }

        using var client = opened.Value;
        var started = await ledger.BeginPreviewAsync(id, actor, model, place, model.DailyLimit, ct);
        if (started.IsFailure) return started.Error;
        AssistantChannelProviderResponse response;
        try
        {
            response = isCurrent is not null && !await isCurrent(ct)
                ? new(null, NothingSent, AssistantErrors.TurnNotFound.Code)
                : await InvokeAsync(client, messages, model.OffersAuthoring, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            response = new(null, null, AssistantErrors.ProviderUncertainCode);
        }

        using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        var proposed = response.FailureCode is null ? parse(response.Text) : null;
        var binding = new AssistantFinancialBinding(actor.OwnerUserId, actor.Access, actor.TenantId);
        var saved = await ledger.FinishPreviewAsync(started.Value, binding, response, proposed is not null, finish.Token, model.OffersAuthoring);
        if (saved.IsFailure) return saved.Error;
        if (response.FailureCode == AssistantErrors.TurnNotFound.Code) return AssistantErrors.TurnNotFound;
        await settings.RecordProviderOutcomeAsync(model.Binding.Mode, response.FailureCode, model.Version, finish.Token);
        return proposed is null ? AssistantErrors.ProviderUnavailable : proposed;
    }

    private async Task<AssistantChannelProviderResponse> InvokeAsync(IChatClient client, IReadOnlyList<ChatMessage> messages,
        bool offersAuthoring, CancellationToken ct)
    {
        if (!offersAuthoring) return await provider.InvokeAsync(client, messages, ct);
        var response = await authoring.InvokeAuthoringAsync(client, messages, [], ct);
        return new(response.Text, response.Usage, response.FailureCode);
    }
}
