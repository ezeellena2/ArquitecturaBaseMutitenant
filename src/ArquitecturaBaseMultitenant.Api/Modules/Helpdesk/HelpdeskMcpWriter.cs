using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;

/// <summary>Delega el alta al servicio de la pantalla y conserva la referencia durable que confirma su transacción.</summary>
internal sealed class HelpdeskMcpWriter(IHelpdeskRequestService requests) : IMcpActionWriter
{
    public IReadOnlyList<string> SaveRoutes => ["POST api/organization/helpdesk/requests"];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken cancellationToken)
    {
        if (request is not CreateHelpdeskRequest create) throw new InvalidOperationException("Unknown helpdesk save request.");
        var saved = await requests.CreateForIntegrationAsync(create, cancellationToken);
        return saved.IsSuccess ? McpActionWriteResult.FromReceipt(saved.Value) : saved.Error;
    }
}
