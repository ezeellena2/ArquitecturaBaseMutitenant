using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

internal sealed class WhatsAppUnansweredTopicMcpWriter(IWhatsAppUnansweredTopicService service) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["POST api/organization/whatsapp/unanswered-topics/{id}/dismiss"];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct) =>
        request is ConversationTopicDismissRequest dismiss
            ? McpActionWriteResult.Of(await service.DismissAsync(dismiss.Id, dismiss.Version, ct))
            : throw new InvalidOperationException("Unknown unanswered topic save request.");
}
