using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Un formulario pedido como si faltara puede existir y completarse solo en la app: entonces se contesta con su enlace (decisión
/// 302). El texto lo arma el servidor, porque el modelo no puede escribir enlaces.
/// </summary>
internal sealed class WhatsAppAppOnlyFormReplyBuilder(IStructuredFormSource forms, IPublicOrigin origin, ITenantContext tenant)
{
    internal Task<StructuredAppOnlyForm?> FindAsync(ConversationTurn turn, StructuredMissingForm? missing, CancellationToken ct) =>
        missing is null ? Task.FromResult<StructuredAppOnlyForm?>(null) : forms.FindAppOnlyAsync(turn.Recipient, missing.Topic, ct);

    /// <summary>
    /// Lo que se manda en lugar de lo propuesto. Si el turno pasaba la conversación a una persona, la sigue pasando, con este texto. Una
    /// oferta queda como está, y sin respuestas propias permitidas en esa bandeja no se contesta.
    /// </summary>
    internal IReadOnlyList<WhatsAppPlannedAction> Replace(IReadOnlyList<WhatsAppPlannedAction> plan, StructuredAppOnlyForm form,
        ConversationAgentConfig config, StructuredConversationInbox inbox, string culture)
    {
        if (plan.Any(action => action.Candidate is not null)) return plan;
        if (plan.FirstOrDefault(action => action.Kind == ConversationActionKind.Handoff) is { } handoff)
            return [handoff with { Text = Text(form, culture), AppOnlyFormId = form.DefinitionId }];
        if (!ConversationCasePolicy.Allows(config, inbox, ConversationActionKind.AnswerFromKnowledge)) return plan;
        return
        [
            new(new(null, ConversationActionKind.AnswerFromKnowledge, null, null, null, [], []), WhatsAppConversationCharge.Reply)
            {
                Text = Text(form, culture),
                AppOnlyFormId = form.DefinitionId,
            },
        ];
    }

    private string Text(StructuredAppOnlyForm form, string culture) => origin.Value is null
        ? DisplayFormatter.FormatResource(WhatsAppTexts.Get("Assistant.AppOnlyForm", culture), CultureInfo.GetCultureInfo(culture), form.Name)
        : DisplayFormatter.FormatResource(WhatsAppTexts.Get("Assistant.AppOnlyFormLink", culture), CultureInfo.GetCultureInfo(culture), form.Name,
            origin.Absolute(StructuredAuthoringReviewLink.ForLoading(form.DefinitionId, tenant.RequiredTenantId)));
}
