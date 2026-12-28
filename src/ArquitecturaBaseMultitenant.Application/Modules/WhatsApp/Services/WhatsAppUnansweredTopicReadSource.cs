using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Temas sin respuesta de WhatsApp, con la misma puerta que la pantalla de preguntas.</summary>
internal sealed class WhatsAppUnansweredTopicReadSource(IWhatsAppUnansweredTopicService topics) : IReadCapabilitySource
{
    private readonly ConversationTopicReadBuilder _reader = new(topics, "org_whatsapp_unanswered_topics", WhatsAppFeature.Key, Permissions.WhatsApp.Manage,
        "api/organization/whatsapp/unanswered-topics", "business.whatsapp.unanswered");

    public ResourceManager Texts => WhatsAppTexts.ResourceManager;
    public IReadOnlyList<ReadCapability> Capabilities => _reader.Capabilities;

    public Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct) =>
        _reader.ExecuteAsync(capability, arguments, ct);
}
