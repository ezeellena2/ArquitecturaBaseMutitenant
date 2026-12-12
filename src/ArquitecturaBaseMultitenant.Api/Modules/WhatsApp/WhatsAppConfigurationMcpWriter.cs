using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

internal sealed class WhatsAppConfigurationMcpWriter(IWhatsAppAgentDirectoryService directory,
    IOrganizationWhatsAppTeamService teams, IWhatsAppAttentionService attention, IFeatureService features) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } =
    [
        "POST api/organization/whatsapp/assistant/agents",
        "PUT api/organization/whatsapp/assistant/agents/{id}",
        "POST api/organization/whatsapp/assistant/agents/{id}/deactivation",
        "PUT api/organization/whatsapp/teams/{id}/assistant",
        "PUT api/organization/whatsapp/attention",
    ];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct)
    {
        if (!await features.IsEnabledAsync("assistant", ct)) return CapabilityErrors.NotAvailable;
        return request switch
        {
            CreateAgentActionRequest create => await CreateAsync(create, ct),
            SaveAgentActionRequest update => McpActionWriteResult.Of(await directory.SaveAsync(update.Id, update.Configuration, ct)),
            DeactivateAgentActionRequest remove => McpActionWriteResult.Of(await directory.SetActiveAsync(remove.Id, false, remove.Version, ct)),
            AssignTeamAgentActionRequest assign => McpActionWriteResult.Of(await teams.AssignAssistantAsync(assign.Id, assign.AssistantId, assign.Version, ct)),
            WhatsAppAttentionSettings settings => McpActionWriteResult.Of(await attention.SaveAsync(settings, ct)),
            _ => throw new InvalidOperationException("Unknown WhatsApp configuration save request."),
        };
    }

    private async Task<Result<McpActionWriteResult>> CreateAsync(CreateAgentActionRequest request, CancellationToken ct)
    {
        var result = await directory.CreateAsync(request.Name, ct);
        return result.IsFailure ? result.Error : McpActionWriteResult.FromReceipt(result.Value);
    }
}
