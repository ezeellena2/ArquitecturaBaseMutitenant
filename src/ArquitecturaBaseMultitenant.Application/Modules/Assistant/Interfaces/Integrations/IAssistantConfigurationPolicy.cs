using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

public interface IAssistantConfigurationPolicy
{
    Task<Result<AssistantRuntimeConfiguration>> ResolveAsync(CancellationToken cancellationToken);

    /// <summary>Resuelve el modelo calificado sin cambiar la financiación ni los límites de quien pide.</summary>
    Task<Result<AssistantRuntimeConfiguration>> ResolveAuthoringAsync(CancellationToken cancellationToken);
}
