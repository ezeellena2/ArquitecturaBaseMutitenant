using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

/// <summary>Las lecturas que enumeran otras capacidades respetan además el alcance de la pregunta en curso.</summary>
internal interface IAssistantTurnReadSource : IReadCapabilitySource
{
    Task<Result<CapabilityData>> ExecuteInTurnAsync(ReadCapability capability, CapabilityArguments arguments,
        AssistantToolOffer? offer, CancellationToken cancellationToken);
}
