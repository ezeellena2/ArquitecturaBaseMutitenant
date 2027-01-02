using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Enruta por la acción bloqueada para el chat actual, sin aceptar destinos ni permisos del proveedor.</summary>
internal sealed class WhatsAppAssistantButtonWriter(IWhatsAppAssistantActionRepository actions, WhatsAppResponseMenuWriter menus,
    WhatsAppModulePolicy modules, WhatsAppAuthoringButtonWriter authoring, WhatsAppPersonActionWriter people)
{
    /// <summary>El botón que confirma lo que preparó el Asistente de un empleado, también si a Internos lo atienden personas.</summary>
    internal Task<bool> TryPersonAsync(Guid organizationId, WhatsAppChat chat, WhatsAppChatMessage tap, WhatsAppAuthoringButtonContext button,
        DateTime nowUtc, CancellationToken ct) => people.TrySealAsync(organizationId, chat, tap, button.ReplyId, nowUtc, ct);

    /// <summary>La opción que ofreció el Asistente de la persona sigue como un mensaje suyo, también si a Internos lo atienden personas.</summary>
    internal async Task<bool> IsPersonChoiceAsync(WhatsAppChat chat, WhatsAppAuthoringButtonContext button, CancellationToken ct) =>
        chat.Inbox == WhatsAppInbox.Internal
        && (WhatsAppAssistantButtonPayload.TryRead(button.ReplyId, out var id, out _) || WhatsAppDocumentChoicePayload.TryRead(button.ReplyId, out id, out _))
        && await actions.FindAsync(chat.Inbox, chat.Id, id, ct) is { Kind: WhatsAppPersonActionKind.Answer };

    internal async Task<bool> TryMenuAsync(WhatsAppChat chat, WhatsAppInboundChannel channel,
        WhatsAppAuthoringButtonContext button, DateTime nowUtc, CancellationToken ct)
    {
        var list = WhatsAppDocumentChoicePayload.TryRead(button.ReplyId, out var id, out var position);
        if (!list && !WhatsAppAssistantButtonPayload.TryRead(button.ReplyId, out id, out position)) return false;
        if (await actions.GetForUpdateAsync(chat.Id, id, ct) is not { } question) return !list;
        if (WhatsAppAssistantActionDetails.Read(question.Details)?.ResponseMenu is not { } menu) return false;

        if (button.WasAssistant && list == (menu.Rows is not null))
            await menus.ApplyAsync(chat, channel, question, menu, position, nowUtc, ct);
        return true;
    }

    internal async Task<bool> TryAuthoringAsync(WhatsAppChat chat, WhatsAppAuthoringButtonContext button, DateTime nowUtc, CancellationToken ct)
    {
        if (!WhatsAppAssistantButtonPayload.TryRead(button.ReplyId, out var id, out var position) ||
            await actions.GetForUpdateAsync(chat.Id, id, ct) is not { ProposalId: not null } question) return false;
        await WriteAuthoringAsync(chat, question, position, button, nowUtc, ct);
        return true;
    }

    internal async Task<bool> ShouldScheduleAsync(WhatsAppChat chat, Guid sourceMessageId, WhatsAppAuthoringButtonContext button,
        DateTime nowUtc, CancellationToken ct)
    {
        if (!WhatsAppAssistantButtonPayload.TryRead(button.ReplyId, out var actionId, out var position)
            || await IsPersonChoiceAsync(chat, button, ct)) return true;
        if (await actions.GetForUpdateAsync(chat.Id, actionId, ct) is not { } question) return false;
        if (question.ProposalId is not null)
        {
            await WriteAuthoringAsync(chat, question, position, button, nowUtc, ct);
            return false;
        }

        if (!button.WasAssistant || chat.AttentionMode != WhatsAppAttentionMode.Assistant || !chat.IsWindowOpen(nowUtc) ||
            !await modules.IsAssistantCurrentEnabledAsync(ct) ||
            WhatsAppAssistantActionDetails.Read(question.Details)?.Buttons is not { } buttons || position >= buttons.Count) return false;

        if (buttons[position] is not { DefinitionId: { } definitionId, VersionId: { } versionId }) return question.TrySelectButton(position);
        await menus.ApplyPrepaidAsync(chat, sourceMessageId, question, position, definitionId, versionId, nowUtc, ct);
        return false;
    }

    private async Task WriteAuthoringAsync(WhatsAppChat chat, WhatsAppAssistantAction question, int position,
        WhatsAppAuthoringButtonContext button, DateTime nowUtc, CancellationToken ct) =>
        await authoring.WriteAsync(chat, question, position, button, await modules.IsAssistantCurrentEnabledAsync(ct), nowUtc, ct);
}
