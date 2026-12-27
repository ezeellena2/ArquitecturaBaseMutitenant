using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Engagement;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;

/// <summary>
/// La lectura de las interacciones de quien pregunta como persona (ADR 0074): las de cada <c>IConsumerInteractionSource</c>,
/// juntas por <see cref="AssistantInteractionsBuilder"/>, que solo existe en el Asistente.
/// </summary>
internal sealed class AssistantInteractionReadSource(AssistantInteractionsBuilder interactions) : IReadCapabilitySource
{
    internal const string Interactions = "my_interactions";

    public ResourceManager Texts => AssistantTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Interactions, 1, Access.Consumer, [], null, [CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Person,
            Routes = [],
            Screen = null,
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Interactions) throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not the interactions capability.");
        var result = await interactions.ListAsync(new ListConsumerInteractionsRequest { Page = arguments.Page, PageSize = arguments.PageSize }, cancellationToken);
        if (result.IsFailure) return result.Error;
        var page = result.Value;
        return CapabilityValue.Of(page, new CapabilityAssistantProjection(new
        {
            Items = page.Items.Take(CapabilityLimits.PageRows).ToArray(),
            page.TotalCount,
            page.HasNext,
            Partial = false,
        }, Array.Empty<CapabilitySubject>()));
    }
}
