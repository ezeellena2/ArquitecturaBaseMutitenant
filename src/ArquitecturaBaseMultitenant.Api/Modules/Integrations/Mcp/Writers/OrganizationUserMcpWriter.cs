using ArquitecturaBaseMultitenant.Api.AssistantActions;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;

/// <summary>Adapta a MCP el resultado de Usuarios sin volver a ejecutar el guardado.</summary>
internal sealed class OrganizationUserMcpWriter(IOrganizationUserService service) : IMcpActionWriter
{
    private readonly OrganizationUserActionWriter _writer = new(service);

    public IReadOnlyList<string> SaveRoutes => _writer.SaveRoutes;

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct)
    {
        var result = await _writer.WriteAsync(request, ct);
        return result.IsFailure ? result.Error : new McpActionWriteResult(result.Value.Value, result.Value.Reference);
    }
}
