using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed class FormMissingTopicMcpWriter(IFormMissingTopicService service) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["POST api/organization/forms/missing/{id}/dismiss"];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct) =>
        request is ConversationTopicDismissRequest dismiss
            ? McpActionWriteResult.Of(await service.DismissAsync(dismiss.Id, dismiss.Version, ct))
            : throw new InvalidOperationException("Unknown missing form topic save request.");
}
