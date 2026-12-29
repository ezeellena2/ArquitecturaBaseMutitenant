using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Identifica la operación que falló para poder orientar sin exponer detalles internos.</summary>
internal enum WhatsAppGuidanceFailure { Audio, Authoring, Document }

/// <summary>Ofrece orientación en el idioma del destinatario sin invocar el modelo ni cambiar la atención del chat.</summary>
internal sealed class WhatsAppGuidanceWriter(WhatsAppResponseMenuGuard guard, Predicate<WhatsAppChat> canOffer,
    WhatsAppRecipientCultureResolver cultures, ITenantSettingsReader settings, WhatsAppAssistantCounterGuard counter,
    WhatsAppReplyIssuer replies, WhatsAppConversationMessageWriter messages, IWhatsAppAssistantActionRepository actions)
{
    internal async Task<WhatsAppResponseMenu?> CaptureAsync(WhatsAppChat chat, Guid? agentId, ConversationAgentConfig expected,
        IReadOnlyList<WhatsAppPlannedAction> plan, CancellationToken ct)
    {
        var scope = await guard.ReadAsync(chat, agentId, false, ct);
        if (scope is null || expected.Identity?.Id != agentId || expected.Version != scope.Config.Version ||
            expected.KnowledgeVersion != scope.Config.KnowledgeVersion ||
            plan.Any(step => !ConversationCasePolicy.Allows(scope.Config, scope.Inbox, step.Kind))) return null;
        var hasDestination = plan.Any(step => step.Kind is ConversationActionKind.AskButtons or ConversationActionKind.Handoff);
        return scope.Menu with { Interactive = !hasDestination && canOffer(chat) };
    }

    internal Task<Result> WriteFailureAsync(WhatsAppChat chat, Guid turnId, WhatsAppGuidanceFailure cause, DateTime nowUtc,
        CancellationToken ct) => WriteAsync(chat, turnId, null, WhatsAppNeedsPersonReason.AssistantFailed, nowUtc, ct, cause);

    internal async Task<Result> WriteAsync(WhatsAppChat chat, Guid turnId, ConversationAgentConfig? expected,
        WhatsAppNeedsPersonReason? reason, DateTime nowUtc, CancellationToken ct, WhatsAppGuidanceFailure? cause = null)
    {
        if (chat.AttentionMode != WhatsAppAttentionMode.Assistant || chat.IsTaken || !chat.IsWindowOpen(nowUtc)
            || await actions.HasAppliedTurnAsync(chat.Id, turnId, ct)
            || await settings.FindCurrentAsync(ct) is not { } organization
            || await guard.ReadCurrentAsync(chat, false, ct) is not { } scope
            || expected is not null && (scope.Config.Identity?.Id != expected.Identity?.Id || scope.Config.Version != expected.Version)
            || await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } window) return Result.Success();

        var culture = await cultures.ResolveAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct);
        var config = scope.Config;
        var menu = scope.Menu with { Interactive = canOffer(chat) };
        var key = (cause, reason) switch
        {
            (WhatsAppGuidanceFailure.Audio, _) => "Action.Channel.TranscriptionFailed",
            (WhatsAppGuidanceFailure.Document, _) => "Flow.DocumentOfferNeedsReview",
            (WhatsAppGuidanceFailure.Authoring, _) => "Menu.AuthoringUnclear",
            (_, null) => "Menu.Greeting",
            (_, WhatsAppNeedsPersonReason.MonthlyLimit) => "Menu.MonthlyLimit",
            _ => "Menu.Failure",
        };
        var text = WhatsAppTexts.Get(key, culture);
        var limits = ConversationCasePolicy.LimitsFor(config, scope.Inbox);
        if (WhatsAppReplyPolicy.Check(text, limits.MaxReplyLength).IsFailure) return Result.Success();
        var step = new WhatsAppPlannedAction(new(null, ConversationActionKind.ExactReply, null, text, null, [], []),
            WhatsAppConversationCharge.Reply);
        var admission = await counter.TryReserveAsync(chat.Id, organization.DefaultTimeZoneId, [step], limits, ct);
        if (admission.LimitReached is not null) return Result.Success();

        var details = new WhatsAppAssistantActionDetails(text, null, null, ReasonCode: cause?.ToString() ?? reason?.ToString()) { ResponseMenu = menu };
        var action = WhatsAppAssistantAction.Decide(chat.Id, turnId, 0, step.Kind.ToString(), null, null,
            details.Write(), nowUtc, config.Identity?.Id);
        var reservation = admission.Reservations[step.Charge].Key;
        await SendAsync(chat, action, window.Value, text, menu, nowUtc, ct, culture);
        action.SealQuota((int)reservation.Purpose, reservation.WindowKey, reservation.SubjectHash);
        actions.Add(action);
        return Result.Success();
    }

    internal async Task SendAsync(WhatsAppChat chat, WhatsAppAssistantAction action, WhatsAppAssistantReplyWindow window,
        string text, WhatsAppResponseMenu menu, DateTime nowUtc, CancellationToken ct, string? culture = null)
    {
        var buttons = menu.Interactive
            ? WhatsAppResponseMenu.Buttons(action.Id, culture ?? await cultures.ResolveAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct))
            : null;
        var id = replies.IssueAssistant(chat, window, text, buttons, tracked: true);
        var message = await messages.AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, null, null, text, id, null, nowUtc, ct);
        action.SealDelivery(message.Id, id);
    }
}
