using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;

/// <summary>Consulta acotada del catálogo personal. Resuelve el servicio al ejecutar, una vez reunidas las fuentes.</summary>
internal sealed class AssistantCatalogReadSource(Func<IAssistantCapabilityCatalogService> service, IExecutionActorContext actors)
    : IAssistantTurnReadSource
{
    internal const string Catalog = "assistant_catalog";
    public ResourceManager Texts => AssistantTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Catalog, 1, null, [], "assistant", [new("search", "string"), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            AccessPermissions = new Dictionary<Access, string>
            {
                [Access.Business] = Permissions.Assistant.Use,
                [Access.Platform] = PlatformPermissions.Assistant.Use,
            },
            Exposure = CapabilityExposure.Person.Without(CapabilityChannel.WhatsApp, "Esta guía está disponible en el Asistente de la aplicación."),
            Routes = ["GET api/me/assistant/capabilities", "GET api/organization/assistant/capabilities", "GET api/platform/assistant/capabilities"],
            Screen = CapabilityScreen.PerAccess(business: "business.assistant.capabilities",
                consumer: "personal.assistant.capabilities", platform: "platform.assistant.capabilities"),
        },
    ];

    public Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken) =>
        ExecuteInTurnAsync(capability, arguments, null, cancellationToken);

    public async Task<Result<CapabilityData>> ExecuteInTurnAsync(ReadCapability capability, CapabilityArguments arguments,
        AssistantToolOffer? offer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Catalog) throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not the catalog capability.");
        // El catálogo localiza ejemplos y títulos con la cultura de interfaz. El worker no hereda el idioma de la petición.
        if (actors.Actor is { } actor) CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(actor.Culture);
        var result = await service().ListAsync(false, cancellationToken);
        if (result.IsFailure) return result.Error;
        var terms = IdentifierNormalizer.ToAsciiIdentifier(arguments.Text("search") ?? string.Empty, ' ')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = result.Value.Areas.SelectMany(area => area.Items.Select(item => new { area.Area, Item = item }))
            .Where(row => offer is null || offer.Includes(row.Item))
            .Where(row => Matches($"{row.Area} {row.Item.Example} {row.Item.Description}")).ToArray();
        if (rows.Length == 0 && terms.Length > 0)
        {
            var messages = result.Value.Explanations.Where(item => Matches($"{item.Example} {item.Description}"))
                .Select(item => item.Message).Distinct(StringComparer.Ordinal).Take(2).ToArray();
            var explanation = messages.Length == 1 ? messages[0] : AssistantTexts.Get("Catalog.NoMatch");
            return new AssistantCapabilityProjectionToolData(new { Items = Array.Empty<object>(), Explanation = explanation }, [])
            { AdditionalRequirements = result.Value.Requirements };
        }
        var size = Math.Min(arguments.PageSize, CapabilityLimits.PageRows);
        var items = rows.Skip((arguments.Page - 1) * size).Take(size).ToArray();
        return new AssistantCapabilityProjectionToolData(new
        {
            Items = items,
            Total = rows.Length,
            Partial = rows.Length > items.Length,
        }, [])
        {
            AdditionalRequirements = result.Value.Requirements,
            DiscoveredTools = terms.Length == 0 ? [] : items.SelectMany(row => AssistantToolSelectionPolicy.Discovered(row.Item))
                .Distinct(StringComparer.Ordinal).ToArray(),
        };

        bool Matches(string text)
        {
            var normalized = IdentifierNormalizer.ToAsciiIdentifier(text, ' ');
            return terms.All(term => normalized.Contains(term, StringComparison.Ordinal));
        }
    }
}
