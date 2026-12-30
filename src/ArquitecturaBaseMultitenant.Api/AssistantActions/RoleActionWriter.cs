using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.AssistantActions;

/// <summary>Aplica las acciones de Roles con el mismo servicio y los comprobantes del área.</summary>
internal sealed class RoleActionWriter(IRoleService service) : IAssistantActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["POST api/roles", "PUT api/roles/{id}", "DELETE api/roles/{id}"];

    public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken ct) => request switch
    {
        CreateRoleRequest create => await CreateAsync(create, ct),
        UpdateRoleRequest update => AssistantActionWriteResult.Of(await service.UpdateAsync(update, ct)),
        DeleteRoleRequest remove => await RemoveAsync(remove, ct),
        _ => throw new InvalidOperationException("Unknown role save request."),
    };

    private async Task<Result<AssistantActionWriteResult>> CreateAsync(CreateRoleRequest request, CancellationToken ct)
    {
        var result = await service.CreateAsync(request, ct);
        return result.IsFailure ? result.Error : AssistantActionWriteResult.FromReceipt(IntegrationWriteReceipts.RoleCreated(result.Value));
    }

    private async Task<Result<AssistantActionWriteResult>> RemoveAsync(DeleteRoleRequest request, CancellationToken ct)
    {
        var result = await service.DeleteAsync(request, ct);
        return result.IsFailure ? result.Error : new AssistantActionWriteResult(new { removed = true });
    }
}
