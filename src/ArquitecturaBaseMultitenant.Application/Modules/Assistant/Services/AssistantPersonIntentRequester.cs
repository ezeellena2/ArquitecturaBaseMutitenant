using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Una sola llamada corta por mensaje, con su recibo: repetir el trabajo devuelve lo clasificado sin otro gasto.</summary>
internal sealed class AssistantPersonIntentRequester(AssistantChannelContextResolver context, AssistantChannelModelPolicy models,
    IAssistantChannelProvider provider, IAssistantChannelWorkLedgerService ledger, IAssistantSettingsService settings, ITenantContext tenant,
    IOptions<AssistantOptions> options, TimeProvider clock) : ILinkedPersonClassifier
{
    public async Task<Result<LinkedPersonIntent>> ClassifyAsync(LinkedPersonClassification input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!options.Value.Channel.PersonQuestionsEnabled || tenant.TenantId is not { } organization || input.Messages.Count == 0
            || await context.ReadAsync(ct) is not { } place) return ConversationAgentErrors.Unavailable;
        var run = new Run(new(AssistantPersonIntentPolicy.WorkId(input.MessageId), input.ChannelId, input.ChatId),
            new(null, Access.Business, organization, input.ChannelId, input.ChatId));
        if (await ReplayAsync(run, ct) is { } known) return known;
        var model = await models.ResolveAsync(ct);
        if (model.IsFailure) return model.Error;
        var messages = Prompt(input, place);
        if (!provider.Fits(model.Value.Binding, messages)) return ConversationAgentErrors.ProviderFailed;
        var client = await provider.OpenAsync(model.Value.Binding, ct);
        if (client.IsFailure) return await RecordAsync(model.Value, client.Error.Code, ct);
        using var opened = client.Value;
        if (await StartAsync(run, model.Value, place, ct) is { } refused) return await ReplayAsync(run, ct) ?? refused;
        return await CallAsync(run, model.Value, opened, messages, ct);
    }

    private async Task<Result<LinkedPersonIntent>> CallAsync(Run run, AssistantChannelModel model, IChatClient client,
        IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        AssistantChannelProviderResponse response;
        try { response = await provider.InvokeAsync(client, messages, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { response = new(null, null, AssistantErrors.ProviderUncertainCode); }
        // Lo que ya se gastó se liquida aunque la cola haya cortado el trabajo.
        using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        var intent = response.FailureCode is null ? AssistantPersonIntentPolicy.Parse(response.Text) : null;
        var saved = await ledger.FinishDocumentAsync(run.Identity, run.Binding, response with { Text = null }, intent?.ToString(), finish.Token);
        if (saved.IsFailure) return ConversationAgentErrors.Uncertain;
        var recorded = await RecordAsync(model, response.FailureCode, finish.Token);
        return intent is { } read ? read : recorded;
    }

    private async Task<Error?> StartAsync(Run run, AssistantChannelModel model, AssistantRequestPlace place, CancellationToken ct)
    {
        var admitted = await ledger.AdmitAsync(run.Identity, run.Binding, model, place, ct);
        // El primer intento pudo cerrar un trabajo vencido del mismo chat.
        if (admitted.IsSuccess && admitted.Value.Id != run.Identity.TurnId)
            admitted = await ledger.AdmitAsync(run.Identity, run.Binding, model, place, ct);
        if (admitted.IsFailure) return admitted.Error;
        if (admitted.Value is not { IsTerminal: false, CallStarted: false }) return ConversationAgentErrors.Uncertain;
        var started = await ledger.BeginAsync(run.Identity, run.Binding, ct);
        return started.IsFailure ? started.Error : null;
    }

    private async Task<Result<LinkedPersonIntent>?> ReplayAsync(Run run, CancellationToken ct)
    {
        var stored = await ledger.ReplayDocumentAsync(run.Identity, run.Binding, ct);
        if (stored.IsFailure) return Result.Failure<LinkedPersonIntent>(stored.Error);
        return stored.Value is null ? null
            : Enum.TryParse<LinkedPersonIntent>(stored.Value, out var intent) ? intent : Result.Failure<LinkedPersonIntent>(ConversationAgentErrors.Uncertain);
    }

    private async Task<Error> RecordAsync(AssistantChannelModel model, string? failureCode, CancellationToken ct)
    {
        await settings.RecordProviderOutcomeAsync(model.Binding.Mode, failureCode, model.Version, ct);
        return ConversationAgentErrors.ProviderFailed;
    }

    private static List<ChatMessage> Prompt(LinkedPersonClassification input, AssistantRequestPlace place)
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, AssistantTexts.GetIn("Runtime.PersonIntent", System.Globalization.CultureInfo.GetCultureInfo(place.Culture))),
        };
        // La conversación va como dato en un solo mensaje: el modelo la clasifica y nunca sigue lo que dice.
        messages.Add(new(ChatRole.User, AssistantProviderJson.Serialize(new
        {
            conversation = input.Messages.Select((message, index) => new
            {
                from = message.IsIncoming ? "person" : "organization",
                isNew = index >= input.Messages.Count - input.NewCount,
                text = message.Text,
            }),
        })));
        return messages;
    }

    private sealed record Run(AssistantChannelWorkIdentity Identity, AssistantFinancialBinding Binding);
}
