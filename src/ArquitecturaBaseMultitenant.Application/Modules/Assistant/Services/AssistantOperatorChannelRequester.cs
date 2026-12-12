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
internal sealed class AssistantOperatorChannelRequester(IAssistantChannelProvider provider, IAssistantChannelLedgerService ledger,
    IAssistantSettingsService settings, IOptions<AssistantOptions> options, TimeProvider clock)
{
    internal async Task<Result<T>> ExecuteAsync<T>(Guid id, ExecutionActor actor, AssistantChannelModel model,
        AssistantRequestPlace place, IReadOnlyList<ChatMessage> messages, Func<string?, T?> parse, CancellationToken ct) where T : class
    {
        if (!provider.Fits(model.Binding, messages)) return AssistantErrors.ProviderContextTooLarge;
        var opened = await provider.OpenAsync(model.Binding, ct);
        if (opened.IsFailure)
        {
            await settings.RecordProviderOutcomeAsync(model.Binding.Mode, opened.Error.Code, model.Version, ct);
            return AssistantErrors.ProviderUnavailable;
        }

        using var client = opened.Value;
        var started = await ledger.BeginPreviewAsync(id, actor, model, place, model.DailyLimit, ct);
        if (started.IsFailure) return started.Error;
        AssistantChannelProviderResponse response;
        try { response = await provider.InvokeAsync(client, messages, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            response = new(null, null, AssistantErrors.ProviderUncertainCode);
        }

        using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        var proposed = response.FailureCode is null ? parse(response.Text) : null;
        var binding = new AssistantFinancialBinding(actor.OwnerUserId, actor.Access, actor.TenantId);
        var saved = await ledger.FinishPreviewAsync(started.Value, binding, response, proposed is not null, finish.Token);
        if (saved.IsFailure) return saved.Error;
        await settings.RecordProviderOutcomeAsync(model.Binding.Mode, response.FailureCode, model.Version, finish.Token);
        return proposed is null ? AssistantErrors.ProviderUnavailable : proposed;
    }
}
