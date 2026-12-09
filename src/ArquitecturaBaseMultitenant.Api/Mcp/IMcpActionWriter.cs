using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Mcp;

/// <summary>Adapta un pedido ya validado al servicio de la misma ruta HTTP.</summary>
internal interface IMcpActionWriter
{
    IReadOnlyList<string> SaveRoutes { get; }

    Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken cancellationToken);
}
