using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>La política capturada por esta operación y los tiempos internos del motor.</summary>
internal sealed class AssistantRuntimePolicy(IOptions<AssistantOptions> technical, IAssistantOperationsReader operations)
{
    internal AssistantOptions Technical => technical.Value;
    internal Task<AssistantOperationsResponse> ReadAsync(CancellationToken ct) => operations.ReadAsync(ct);
    internal async Task<TimeSpan> TurnTimeoutAsync(CancellationToken ct) =>
        TimeSpan.FromSeconds((await operations.ReadAsync(ct)).TurnTimeoutSeconds);
}
