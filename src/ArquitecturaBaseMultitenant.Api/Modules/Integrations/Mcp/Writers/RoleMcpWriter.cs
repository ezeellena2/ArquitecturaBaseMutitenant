using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;

internal sealed class RoleMcpWriter(IRoleService service) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["POST api/roles", "PUT api/roles/{id}", "DELETE api/roles/{id}"];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct) => request switch
    {
        CreateRoleRequest create => await CreateAsync(create, ct),
        UpdateRoleRequest update => McpActionWriteResult.Of(await service.UpdateAsync(update, ct)),
        DeleteRoleRequest remove => await RemoveAsync(remove, ct),
        _ => throw new InvalidOperationException("Unknown role save request."),
    };

    private async Task<Result<McpActionWriteResult>> CreateAsync(CreateRoleRequest request, CancellationToken ct)
    {
        var result = await service.CreateAsync(request, ct);
        return result.IsFailure ? result.Error : McpActionWriteResult.FromReceipt(IntegrationWriteReceipts.RoleCreated(result.Value));
    }

    private async Task<Result<McpActionWriteResult>> RemoveAsync(DeleteRoleRequest request, CancellationToken ct)
    {
        var result = await service.DeleteAsync(request, ct);
        return result.IsFailure ? result.Error : new McpActionWriteResult(new { removed = true });
    }
}
