using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed class FormCatalogMcpWriter(IFormCatalogService service) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["PUT api/organization/forms/catalogs/{id}"];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct) =>
        request is UpdateFormCatalogRequest update
            ? McpActionWriteResult.Of(await service.UpdateAsync(update, ct))
            : throw new InvalidOperationException("Unknown form catalog save request.");
}
