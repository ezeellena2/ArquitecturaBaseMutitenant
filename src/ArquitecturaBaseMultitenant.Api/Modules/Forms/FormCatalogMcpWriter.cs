using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed class FormCatalogMcpWriter(IFormCatalogService service) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } =
        ["PUT api/organization/forms/catalogs/{id}", "DELETE api/organization/forms/catalogs/{id}"];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct) => request switch
    {
        UpdateFormCatalogRequest update => McpActionWriteResult.Of(await service.UpdateAsync(update, ct)),
        DiscardFormCatalogProposalRequest discard => await DiscardAsync(discard, ct),
        _ => throw new InvalidOperationException("Unknown form catalog save request."),
    };

    private async Task<Result<McpActionWriteResult>> DiscardAsync(DiscardFormCatalogProposalRequest request, CancellationToken ct)
    {
        var result = await service.DiscardProposalAsync(request, ct);
        return result.IsFailure ? result.Error : new McpActionWriteResult(new { removed = true });
    }
}
