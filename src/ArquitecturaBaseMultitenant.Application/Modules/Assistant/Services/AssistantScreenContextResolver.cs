using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Resultado de releer el contexto de pantalla al inicio del turno: dato para el modelo y metadatos para guardar.</summary>
internal sealed record AssistantScreenContextResolution(
    string DataJson,
    IReadOnlyList<Guid> SubjectUserIds,
    IReadOnlyList<Guid> SubjectMemberIds,
    IReadOnlyList<AssistantSubjectLabel> SubjectLabels,
    AssistantStoredSource? Source,
    string? QueryKey,
    AssistantReadRequirement? Requirement = null);

/// <summary>
/// Relee en solo lectura la pantalla y, si corresponde, el registro enviado con el mensaje del usuario al empezar el turno.
/// Nunca corta el turno por falta de permisos: sin acceso a la pantalla con registro devuelve «Ya no puedo ver eso», y si puede
/// abrir la pantalla pero no correr la lectura declarada (IA-13) sigue con la pantalla sola sin consultar existencia.
/// </summary>
internal sealed class AssistantScreenContextResolver(
    AssistantScreenCatalog screens,
    AssistantScreenContextPolicy screenPolicy,
    AssistantToolCatalog catalog,
    IHelpArticleReader help,
    IProfileService profiles,
    AssistantHelpAvailabilityPolicy helpAvailability,
    IExecutionActorContext actors)
{
    /// <summary>Identificador de la llamada precargada con el contexto de pantalla (termina en <c>-preload</c>).</summary>
    internal const string PreloadCallId = "screen-context-preload";
    internal const string PreloadKey = "screen_context";

    private static readonly JsonSerializerOptions PayloadJson = new(AssistantProviderJson.Options)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Lo que va al modelo sobre la pantalla. Un registro que <paramref name="fits"/> no admite va solo con su identificador: con él la IA
    /// pide la parte que le haga falta, y no queda anotado como leído.
    /// </summary>
    internal async Task<AssistantScreenContextResolution?> ResolveAsync(AssistantMessageContextResponse context, Func<string, bool> fits,
        CancellationToken ct)
    {
        var actor = actors.Actor ?? throw Invariant.Broken("A worker actor is required.");
        var culture = CultureInfo.GetCultureInfo(actor.Culture);
        var entry = screens.FindByKey(actor.Access, context.Screen);
        if (entry is null) return null;

        if (!await screenPolicy.CanOpenScreenAsync(entry.Screen, ct))
            return context.Record is not null ? Unavailable(culture) : null;

        var screenName = AssistantScreenCatalog.DisplayName(entry, culture);
        var helpTitles = await ResolveHelpTitlesAsync(entry.Screen, actor.Access, actor.Channel, culture, ct);

        if (context.Record is not { } record
            || entry.Screen.Record is not { } spec
            || !string.Equals(record.Type, spec.Type, StringComparison.Ordinal))
        {
            return ScreenOnly(entry.Screen.Key, screenName, context, helpTitles);
        }

        // IA-13: quien abre la pantalla pero no tiene permiso para la lectura del registro sigue con la pantalla sola,
        // sin consultar el registro ni revelar si existe.
        var tool = catalog.Find(spec.Read, spec.Version);
        if (tool is null || !await tool.IsAvailableAsync(ct))
            return ScreenOnly(entry.Screen.Key, screenName, context, helpTitles);

        // Lo que no tiene forma de identificador no nombra ningún registro, como «Sin carpeta» en Formularios: va la pantalla sola.
        var arguments = BuildReadArguments(tool.Capability, spec, record);
        if (arguments is null) return ScreenOnly(entry.Screen.Key, screenName, context, helpTitles);

        var data = await tool.ExecuteAsync(arguments.Value, ct);
        // Antes que nada: si pasó su tiempo, la transacción del alcance quedó abortada y no se puede volver a leer en ella.
        if (data.IsFailure)
            return data.Error.Code == ReportQueryErrors.TimeoutCode ? Unavailable(culture, "Context.ReadTimedOut") : Unavailable(culture);
        if (!await screenPolicy.CanOpenScreenAsync(entry.Screen, ct))
            return Unavailable(culture);

        var subjects = AssistantTurnToolBuilder.SubjectsOf(data.Value);
        if (subjects is null)
            return Unavailable(culture);

        var memberSubjects = AssistantTurnToolBuilder.MemberSubjectsOf(data.Value);
        var labels = AssistantTurnToolBuilder.LabelsOf(data.Value);
        var loaded = new ScreenContextRecordPayload("loaded", record.Type, Sent(spec.Parameter), Sent(spec.ParentParameter),
            AssistantProviderJson.ToNode(data.Value), null);
        var payload = Payload(entry.Screen.Key, screenName, context, helpTitles, loaded);
        if (!fits(payload))
            return Unread(Payload(entry.Screen.Key, screenName, context, helpTitles,
                loaded with { Status = "tooLarge", Data = null, Message = AssistantTexts.GetIn("Context.RecordTooLarge", culture) }));

        return new AssistantScreenContextResolution(
            payload,
            subjects,
            memberSubjects,
            labels,
            new AssistantStoredSource(entry.Screen.Key, record.Id, record.ParentId),
            $"{spec.Read}@{spec.Version}",
            data.Value.Requirement);

        // El identificador tal como se leyó: con él la IA pide el detalle de ese registro y no tiene que buscarlo por el nombre.
        string? Sent(string? parameter) => parameter is null ? null : arguments.Value.GetProperty(parameter).ToString();
    }

    private static string Payload(string screenKey, string screenName, AssistantMessageContextResponse context,
        IReadOnlyList<string> helpTitles, ScreenContextRecordPayload? record) =>
        JsonSerializer.Serialize(new ScreenContextPayload(
            screenKey,
            screenName,
            context.Filtered == true ? true : null,
            context.Unsaved == true ? true : null,
            helpTitles.Count > 0 ? helpTitles : null,
            record), PayloadJson);

    private static AssistantScreenContextResolution ScreenOnly(string screenKey, string screenName,
        AssistantMessageContextResponse context, IReadOnlyList<string> helpTitles) =>
        Unread(Payload(screenKey, screenName, context, helpTitles, null));

    private static AssistantScreenContextResolution Unavailable(CultureInfo culture, string reason = "Context.Unavailable") =>
        Unread(JsonSerializer.Serialize(new ScreenContextPayload(null, null, null, null, null,
            new ScreenContextRecordPayload("unavailable", null, null, null, null, AssistantTexts.GetIn(reason, culture))), PayloadJson));

    /// <summary>Lo que va sin ningún registro leído: no anota personas, ni enlace, ni permisos que volver a mirar.</summary>
    private static AssistantScreenContextResolution Unread(string payload) => new(payload, [], [], [], null, null);

    /// <summary>La pantalla y cada guía que ya viajó con ella deben seguir visibles para poder reutilizar esa precarga.</summary>
    internal async Task<bool> CanReuseAsync(string key, IReadOnlySet<string> previous, IReadOnlySet<string> live, CancellationToken ct)
    {
        if (actors.Actor is not { } actor || screens.FindByKey(actor.Access, key) is not { } entry) return false;
        return !entry.Screen.HelpTopics.Any(topic => previous.Contains(topic) && !live.Contains(topic))
            && await screenPolicy.CanOpenScreenAsync(entry.Screen, ct);
    }

    internal async Task<IReadOnlyList<string>> ResolveHelpTitlesAsync(AssistantScreen? screen, Access access, CapabilityChannel channel,
        CultureInfo culture, CancellationToken ct, ISet<string>? visible = null, IReadOnlySet<string>? limit = null)
    {
        if (screen is { HelpTopics.Count: 0 }) return [];
        var candidates = help.Catalog
            .Where(article => article.Accesses.Contains(access)
                && (limit is null || limit.Contains(article.TopicKey))
                && (screen is null || screen.HelpTopics.Contains(article.TopicKey, StringComparer.Ordinal)))
            .ToArray();
        if (candidates.Length == 0) return [];

        var profile = await profiles.GetAsync(ct);
        if (profile.IsFailure || profile.Value.Access != access) return [];
        var granted = AssistantHelpAvailabilityPolicy.ForHelp(access, profile.Value.EffectivePermissions);

        var modules = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in candidates.SelectMany(article => article.RequiredModules).Distinct(StringComparer.Ordinal))
            if (await helpAvailability.IsAvailableAsync(module, ct)) modules.Add(module);

        var lang = culture.TwoLetterISOLanguageName.ToLowerInvariant();
        var titles = new List<string>(candidates.Length);
        foreach (var article in candidates)
        {
            if (!article.IsVisibleTo(access, granted, modules, channel)) continue;
            visible?.Add(article.TopicKey);
            if (article.Titles.TryGetValue(lang, out var title) || article.Titles.TryGetValue("es", out title))
            {
                if (!string.IsNullOrWhiteSpace(title) && !titles.Contains(title, StringComparer.Ordinal))
                    titles.Add(title);
            }
        }

        return titles;
    }

    internal AssistantStoredSource? ResolveSource(Application.Models.Capabilities.ReadCapability capability, JsonElement arguments, string? helpScreen = null)
    {
        if (actors.Actor?.Access is not { } currentAccess) return null;
        var screenKey = helpScreen ?? capability.Screen?.ForAccess(currentAccess);
        if (string.IsNullOrWhiteSpace(screenKey)) return null;
        var entry = screens.FindByKey(currentAccess, screenKey);
        if (entry is null || (helpScreen is not null && entry.Screen.Record is not null)) return null;
        string? id = null;
        string? parentId = null;
        if (entry.Screen.Record is { } spec && arguments.ValueKind == JsonValueKind.Object)
        {
            id = ReadArgumentString(arguments, spec.Parameter);
            if (spec.ParentParameter is { } parentParam)
                parentId = ReadArgumentString(arguments, parentParam);
        }
        return new AssistantStoredSource(entry.Screen.Key, id, parentId);
    }

    private static string? ReadArgumentString(JsonElement arguments, string name) =>
        arguments.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? value.ToString() : null;
    private static JsonElement? BuildReadArguments(ReadCapability capability, AssistantScreenRecord spec,
        AssistantMessageContextRecordResponse record)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (!TryAddParameter(capability, spec.Parameter, record.Id, values)) return null;
        if (spec.ParentParameter is { } parentParam)
        {
            if (string.IsNullOrWhiteSpace(record.ParentId)
                || !TryAddParameter(capability, parentParam, record.ParentId, values))
                return null;
        }

        if (!values.ContainsKey("page") && capability.Parameters.Any(p => p.Name == "page"))
            values["page"] = 1;
        if (!values.ContainsKey("pageSize") && capability.Parameters.Any(p => p.Name == "pageSize"))
            values["pageSize"] = AssistantTechnicalLimits.QuickRows;

        return JsonSerializer.SerializeToElement(values);
    }

    private static bool TryAddParameter(ReadCapability capability, string name, string rawValue,
        Dictionary<string, object?> target)
    {
        var parameter = capability.Parameters.SingleOrDefault(p => p.Name == name);
        if (parameter is null) return false;
        if (parameter.Type == "integer")
        {
            if (!int.TryParse(rawValue, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return false;
            target[name] = number;
            return true;
        }

        if (parameter.Type == "uuid")
        {
            if (!Guid.TryParse(rawValue, out var parsed) || parsed == Guid.Empty) return false;
            target[name] = parsed.ToString("D");
            return true;
        }

        target[name] = rawValue;
        return true;
    }

    private sealed record ScreenContextPayload(
        string? Screen,
        string? Name,
        bool? Filtered,
        bool? Unsaved,
        IReadOnlyList<string>? HelpTopics,
        ScreenContextRecordPayload? Record);

    private sealed record ScreenContextRecordPayload(string Status, string? Type, string? Id, string? ParentId, JsonNode? Data, string? Message);
}
