using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Prepara la entrega después del commit, releyendo identidad y versión de la decisión.</summary>
internal sealed class HelpdeskChatRequester(IHelpdeskChatRepository drafts, IHelpdeskChatSource source,
    IPayloadProtector protector, TimeProvider clock)
{
    internal async Task<HelpdeskChatReply?> PrepareAsync(Guid chatId, Guid messageId, CultureInfo culture, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (await drafts.IsVerificationAsync(chatId, messageId, ct))
        {
            ct.ThrowIfCancellationRequested();
            return source.IsAvailable ? Notice("Verify", culture) : null;
        }
        var checkpoint = await drafts.ReadAsync(chatId, ct);
        if (checkpoint?.MessageId != messageId || !source.IsAvailable) return null;
        var draft = HelpdeskChatPolicy.Open(protector, chatId, messageId, checkpoint.ProtectedDraft);
        if (draft is null || draft.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime) return null;
        ct.ThrowIfCancellationRequested();
        if (draft.Step is HelpdeskChatStep.Verify or HelpdeskChatStep.Expired or HelpdeskChatStep.Revoked)
            return Notice(draft.Step.ToString(), culture);
        var account = await CurrentAsync(draft, checkpoint, ct);
        if (account is null) return null;
        return draft.Step == HelpdeskChatStep.Confirmed
            ? await ConfirmAsync(draft, checkpoint, account, culture, ct)
            : Prompt(draft, account, culture);
    }

    internal async Task<HelpdeskChatAccount?> CurrentAsync(HelpdeskChatDraft draft, HelpdeskChatCheckpoint checkpoint,
        CancellationToken ct)
    {
        var account = await source.ReadAsync(draft.ChannelId, draft.ChatId, ct);
        if (account is null || await drafts.ReadAsync(draft.ChatId, ct) != checkpoint) return null;
        ct.ThrowIfCancellationRequested();
        return source.IsAvailable && draft.ExpiresAtUtc > clock.GetUtcNow().UtcDateTime
            && HelpdeskChatPolicy.Owns(draft, account) && draft.Photos.Length <= HelpdeskChatPolicy.Limit(account)
            && draft.Choices.All(choice => choice.Organization is null || account.Organizations.Contains(choice.Organization))
            ? account : null;
    }

    private async Task<HelpdeskChatReply?> ConfirmAsync(HelpdeskChatDraft draft, HelpdeskChatCheckpoint checkpoint,
        HelpdeskChatAccount account, CultureInfo culture, CancellationToken ct)
    {
        if (draft.Organization is null || draft.Type is null || draft.Visibility is null || draft.Description is null)
            return null;
        var request = new CreateHelpdeskRequest(draft.Type, HelpdeskTexts.Get("Chat." + draft.Type.Value, culture),
            draft.Description, draft.Visibility, null);
        var submission = new HelpdeskChatSubmission(draft.Id, draft.ChannelId, draft.ChatId, checkpoint.MessageId,
            draft.ExpiresAtUtc, account.UserId, account.MethodId, account.VerifiedAtUtc, draft.Organization, request, draft.Photos);
        var received = await source.SubmitOnceAsync(submission, ct);
        ct.ThrowIfCancellationRequested();
        if (await CurrentAsync(draft, checkpoint, ct) is null) return null;
        return Notice(received ? "Confirmed" : "Uncertain", culture, HelpdeskChatPageBuilder.Label(draft.Organization, draft.OrganizationNumber));
    }

    private static HelpdeskChatReply Notice(string key, CultureInfo culture, params object[] args) =>
        new(DisplayFormatter.FormatResource(HelpdeskTexts.Get("Chat." + key, culture), culture, args),
            new Dictionary<string, string>());

    private static HelpdeskChatReply Prompt(HelpdeskChatDraft draft, HelpdeskChatAccount account, CultureInfo culture)
    {
        var org = HelpdeskChatPageBuilder.Label(draft.Organization, draft.OrganizationNumber);
        var limit = HelpdeskChatPolicy.Limit(account);
        var prompt = draft.Step switch
        {
            HelpdeskChatStep.Description => Format(draft.Type == HelpdeskRequestType.Problem ? "ProblemText" : "ImprovementText", org),
            HelpdeskChatStep.Photos => Format(draft.Photos.Length >= limit ? "Full" : "Photos", org, draft.Photos.Length, limit),
            HelpdeskChatStep.Organization => HelpdeskChatPageBuilder.OrganizationPrompt(draft, culture),
            HelpdeskChatStep.Review => HelpdeskChatPageBuilder.Review(draft, culture),
            HelpdeskChatStep.Change => Format("WhatToChange", org),
            _ => Format(draft.Step.ToString(), org),
        };
        return new(prompt, draft.Choices.ToDictionary(x => x.Token, x => HelpdeskChatPageBuilder.Title(x, culture)));

        string Text(string key) => HelpdeskTexts.Get("Chat." + key, culture);
        string Format(string key, params object[] args) => DisplayFormatter.FormatResource(Text(key), culture, args);
    }
}
