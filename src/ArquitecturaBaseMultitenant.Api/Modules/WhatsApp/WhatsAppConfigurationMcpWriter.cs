using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

internal sealed class WhatsAppConfigurationMcpWriter(IConversationAgentSettings agent, IWhatsAppAttentionService attention,
    IFeatureService features) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } =
        ["PUT api/organization/whatsapp/assistant/agent", "PUT api/organization/whatsapp/attention"];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct)
    {
        // La autorización MCP ya verifica WhatsApp. La ruta HTTP también exige Assistant para estos dos cambios.
        if (!await features.IsEnabledAsync("assistant", ct)) return CapabilityErrors.NotAvailable;
        return request switch
        {
            ConversationAgentConfig configuration => McpActionWriteResult.Of(await agent.SaveAsync(configuration, ct)),
            WhatsAppAttentionSettings inboxes => McpActionWriteResult.Of(await attention.SaveAsync(inboxes, ct)),
            _ => throw new InvalidOperationException("Unknown WhatsApp configuration request."),
        };
    }
}
