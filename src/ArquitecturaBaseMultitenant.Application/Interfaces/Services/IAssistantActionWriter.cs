using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Aplica una solicitud ya preparada y autorizada mediante el servicio de su área.</summary>
public interface IAssistantActionWriter
{
    IReadOnlyList<string> SaveRoutes { get; }

    Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken cancellationToken);
}
