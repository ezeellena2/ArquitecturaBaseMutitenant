using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;

/// <summary>Guarda por el servicio de la pantalla y devuelve la versión y los ajustes de contraste de la marca.</summary>
internal sealed class OrganizationBrandMcpWriter(IOrganizationBrandService service) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["PUT api/organization/brand"];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken cancellationToken) =>
        request is UpdateOrganizationBrandRequest update
            ? McpActionWriteResult.Of(await service.UpdateAsync(update, cancellationToken))
            : throw new InvalidOperationException("Unknown brand save request.");
}
