using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed class FormSettingsMcpWriter(IFormSettingsService service) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["PUT api/organization/forms/settings"];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct) =>
        request is UpdateFormSettingsRequest update
            ? McpActionWriteResult.Of(await service.UpdateOrganizationAsync(update, ct))
            : throw new InvalidOperationException("Unknown Forms settings save request.");
}
