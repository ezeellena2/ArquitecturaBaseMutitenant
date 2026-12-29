using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Temas de formularios que faltan, con la versión que permite confirmar el descarte.</summary>
internal sealed class FormMissingTopicReadSource(IFormMissingTopicService topics) : IReadCapabilitySource
{
    private readonly ConversationTopicReadBuilder _reader = new(topics, "org_form_missing_topics", "forms", Permissions.Forms.Manage,
        "api/organization/forms/missing", "business.forms.missing");

    public ResourceManager Texts => FormsTexts.ResourceManager;
    public IReadOnlyList<ReadCapability> Capabilities => _reader.Capabilities;

    public Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct) =>
        _reader.ExecuteAsync(capability, arguments, ct);
}
