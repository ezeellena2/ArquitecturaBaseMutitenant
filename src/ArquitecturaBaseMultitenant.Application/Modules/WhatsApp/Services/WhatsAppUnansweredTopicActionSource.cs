using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Acción del asistente para descartar una pregunta sin respuesta pendiente de WhatsApp.</summary>
internal sealed class WhatsAppUnansweredTopicActionSource(IConversationTopicActionReader<WhatsAppUnansweredTopic> topics)
    : ConversationTopicActionSource<WhatsAppUnansweredTopic>(topics,
        Error.NotFound("WhatsApp.UnansweredTopic.NotFound", "Unanswered topic not found."))
{
    public static IReadOnlyList<AssistantActionDefinition> Actions { get; } =
        [DismissTopic("unansweredtopics.dismiss", WhatsAppFeature.Key, Permissions.WhatsApp.Manage,
            "api/organization/whatsapp/unanswered-topics", "business.whatsapp.unanswered")];
    public override IReadOnlyList<AssistantActionDefinition> Definitions => Actions;
    public override ResourceManager Texts => WhatsAppTexts.ResourceManager;
}
