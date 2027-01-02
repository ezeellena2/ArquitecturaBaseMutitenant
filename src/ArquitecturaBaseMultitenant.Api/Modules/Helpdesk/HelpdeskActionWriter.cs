using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;

/// <summary>Envía el pedido que una persona confirmó desde su canal, con las mismas reglas y el mismo comprobante que la pantalla.</summary>
internal sealed class HelpdeskActionWriter(IHelpdeskRequestService requests) : IAssistantActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } = ["POST api/organization/helpdesk/requests"];

    public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken cancellationToken)
    {
        if (request is not CreateHelpdeskRequest create) throw new InvalidOperationException("Unknown helpdesk save request.");
        return await requests.CreateFromLinkedChannelAsync(create, cancellationToken);
    }
}
