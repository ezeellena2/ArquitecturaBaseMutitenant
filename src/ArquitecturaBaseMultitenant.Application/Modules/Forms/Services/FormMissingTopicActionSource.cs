using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Acción del asistente para descartar un tema pendiente de formularios que faltan.</summary>
internal sealed class FormMissingTopicActionSource(IConversationTopicActionReader<FormMissingTopic> topics)
    : ConversationTopicActionSource<FormMissingTopic>(topics,
        Error.NotFound("Forms.MissingTopic.NotFound", "Missing form topic not found."))
{
    public static IReadOnlyList<AssistantActionDefinition> Actions { get; } =
        [DismissTopic("missingforms.dismiss", "forms", Permissions.Forms.Manage, "api/organization/forms/missing", "business.forms.missing")];
    public override IReadOnlyList<AssistantActionDefinition> Definitions => Actions;
    public override ResourceManager Texts => FormsTexts.ResourceManager;
}
