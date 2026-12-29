using System.Collections.ObjectModel;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Help;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;

/// <summary>
/// La lectura de la ayuda (ADR 0074), en los tres accesos: solo los artículos del acceso de quien pregunta, de los permisos que
/// tiene y de los módulos prendidos, en su idioma, cada uno vuelto a autorizar antes de devolverlo.
/// </summary>
internal sealed class HelpArticleReadSource(AssistantAccessPolicy policy, IHelpArticleReader help, IProfileService profiles,
    AssistantHelpAvailabilityPolicy availability, ICultureCatalog cultures, ICapabilityCaller caller) : IAssistantTurnReadSource
{
    internal const string Help = "help_article";

    public ResourceManager Texts => AssistantTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Help, 1, null, [], null, [new("topicKey", "string"), new("search", "string")])
        {
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp, "En MCP la ayuda sale por la herramienta dedicada org_help_v1."),
            Routes = [],
            Screen = null,
        },
    ];

    public Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken) =>
        ExecuteInTurnAsync(capability, arguments, null, cancellationToken);

    public async Task<Result<CapabilityData>> ExecuteInTurnAsync(ReadCapability capability, CapabilityArguments arguments,
        AssistantToolOffer? offer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Help) throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not the help capability.");
        var profile = await profiles.GetAsync(cancellationToken);
        if (profile.IsFailure) return profile.Error;
        var me = profile.Value;
        var granted = AssistantHelpAvailabilityPolicy.ForHelp(me.Access, me.EffectivePermissions);
        var modules = new List<string>();
        foreach (var key in help.Catalog.SelectMany(article => article.RequiredModules).Distinct(StringComparer.Ordinal))
            if (await availability.IsAvailableAsync(key, cancellationToken)) modules.Add(key);
        var routes = help.Catalog.Where(article => article.IsVisibleTo(me.Access, granted, modules, caller.Channel))
            .Where(article => offer is null || offer.Topics.Contains(article.TopicKey))
            .Select(article => article.RouteKey).Distinct(StringComparer.Ordinal).ToArray();
        var language = (await new CultureProfiles(cultures).LoadAsync(me.Culture, cancellationToken)).Entry.LanguageCode;
        var articles = await help.SearchAsync(new HelpArticleRequest(arguments.Text("topicKey"), arguments.Text("search")),
            new HelpArticleContext(me.Access, language, routes, granted, modules) { Channel = caller.Channel }, cancellationToken);
        var authorized = new List<AssistantHelpArticleResponse>();
        var requirements = new List<AssistantReadRequirement>();
        foreach (var article in articles)
        {
            if (offer?.Topics.Contains(article.TopicKey) == false) continue;
            var metadata = help.Catalog.SingleOrDefault(row => row.TopicKey == article.TopicKey && row.RouteKey == article.RouteKey);
            if (metadata is null || !metadata.IsVisibleTo(me.Access, granted, modules, caller.Channel)
                || !await IsStillAllowedAsync(me.Access, metadata, cancellationToken)) continue;
            authorized.Add(new AssistantHelpArticleResponse(article.TopicKey, article.Title, article.Text)
            {
                Screen = metadata.OpenScreen ? metadata.RouteKey : null,
            });
            // Una búsqueda puede devolver varios temas. Cada uno conserva sus propias alternativas hasta la entrega.
            if (metadata.Permission is not null || metadata.AnyOfPermissions.Count > 0 || metadata.Module is not null)
                requirements.Add(new(metadata.Permission is { } permission ? [permission] : [],
                    metadata.AnyOfPermissions, metadata.Module, ReadOnlySet<Guid>.Empty));
            foreach (var module in metadata.AlsoRequires)
                requirements.Add(new([], [], module, ReadOnlySet<Guid>.Empty));
        }
        return new AssistantHelpToolData(authorized) { AdditionalRequirements = requirements };
    }

    // El permiso y el módulo pudieron cambiar mientras se leía el artículo: se miran de nuevo, con lo que vale ahora.
    private async Task<bool> IsStillAllowedAsync(Access access, HelpArticleMetadata article, CancellationToken ct)
    {
        foreach (var module in article.RequiredModules)
            if (!await availability.IsAvailableAsync(module, ct)) return false;
        foreach (var choice in article.PermissionChoices)
            if (await policy.CanExecuteAsync(access, choice, null, ct)) return true;
        return false;
    }
}
