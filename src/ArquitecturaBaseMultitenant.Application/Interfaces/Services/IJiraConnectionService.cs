using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Administración de la cuenta técnica compartida, disponible aunque no se haya instalado ningún consumidor.</summary>
public interface IJiraConnectionService
{
    Task<Result<JiraConnectionResponse>> GetAsync(CancellationToken ct);
    Task<Result<JiraConnectionTestResponse>> TestAsync(TestJiraConnectionRequest request, CancellationToken ct);
    Task<Result<JiraConnectionResponse>> SaveAsync(SaveJiraConnectionRequest request, CancellationToken ct);
}
