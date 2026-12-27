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

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(), new AssistantTurnMoneyConverter() },
    };

    internal async Task<AssistantScreenContextResolution?> ResolveAsync(AssistantMessageContextResponse context, CancellationToken ct)
    {
        var actor = actors.Actor ?? throw Invariant.Broken("A worker actor is required.");
        var culture = CultureInfo.GetCultureInfo(actor.Culture);
        var entry = screens.FindByKey(actor.Access, context.Screen);
        if (entry is null) return null;

        if (!await screenPolicy.CanOpenScreenAsync(entry.Screen, ct))
            return context.Record is not null ? Unavailable(culture) : null;

        var screenName = AssistantScreenCatalog.DisplayName(entry, culture);
        var helpTitles = await ResolveHelpTitlesAsync(entry.Screen, actor.Access, culture, ct);

        if (context.Record is not { } record
            || entry.Screen.Record is not { } spec
            || !string.Equals(record.Type, spec.Type, StringComparison.Ordinal))
        {
            return ScreenOnly(entry.Screen.Key, screenName, context, helpTitles);
        }

        // IA-13: quien abre la pantalla pero no tiene permiso para la lectura del registro sigue con la pantalla sola,
        // sin consultar el registro ni revelar si existe.
        var tool = catalog.Find(spec.Read);
        if (tool is null || tool.Capability.Version != spec.Version || !await tool.IsAvailableAsync(ct))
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
        var recordData = JsonSerializer.SerializeToNode(data.Value, data.Value.GetType(), AssistantTurnJson.Options);
        DropEmptyItemFields(recordData);
        var payload = new ScreenContextPayload(
            entry.Screen.Key,
            screenName,
            context.Filtered == true ? true : null,
            context.Unsaved == true ? true : null,
            helpTitles.Count > 0 ? helpTitles : null,
            new ScreenContextRecordPayload("loaded", record.Type, Sent(spec.Parameter), Sent(spec.ParentParameter), recordData, null));

        return new AssistantScreenContextResolution(
            JsonSerializer.Serialize(payload, PayloadJson),
            subjects,
            memberSubjects,
            labels,
            new AssistantStoredSource(entry.Screen.Key, record.Id, record.ParentId),
            $"{spec.Read}@{spec.Version}",
            data.Value.Requirement);

        // El identificador tal como se leyó: con él la IA pide el detalle de ese registro y no tiene que buscarlo por el nombre.
        string? Sent(string? parameter) => parameter is null ? null : arguments.Value.GetProperty(parameter).ToString();
    }

    /// <summary>
    /// Saca los campos vacíos de cada elemento de una lista: en un formulario largo, los de cada pregunta se repetían en cada llamada al
    /// modelo. Los del propio registro quedan, porque «sin dato» también contesta.
    /// </summary>
    private static void DropEmptyItemFields(JsonNode? node, bool isItem = false)
    {
        if (node is JsonArray items)
            foreach (var item in items) DropEmptyItemFields(item, isItem: true);
        if (node is not JsonObject fields) return;
        foreach (var (name, value) in fields.ToArray())
            if (value is not null) DropEmptyItemFields(value, isItem);
            else if (isItem) fields.Remove(name);
    }

    private static AssistantScreenContextResolution ScreenOnly(string screenKey, string screenName,
        AssistantMessageContextResponse context, IReadOnlyList<string> helpTitles)
    {
        var payload = new ScreenContextPayload(
            screenKey,
            screenName,
            context.Filtered == true ? true : null,
            context.Unsaved == true ? true : null,
            helpTitles.Count > 0 ? helpTitles : null,
            null);
        return new AssistantScreenContextResolution(
            JsonSerializer.Serialize(payload, PayloadJson), [], [], [], null, null);
    }

    private static AssistantScreenContextResolution Unavailable(CultureInfo culture, string reason = "Context.Unavailable")
    {
        var message = AssistantTexts.GetIn(reason, culture);
        var payload = new ScreenContextPayload(null, null, null, null, null,
            new ScreenContextRecordPayload("unavailable", null, null, null, null, message));
        return new AssistantScreenContextResolution(
            JsonSerializer.Serialize(payload, PayloadJson), [], [], [], null, null);
    }

    private async Task<IReadOnlyList<string>> ResolveHelpTitlesAsync(AssistantScreen screen, Access access, CultureInfo culture, CancellationToken ct)
    {
        if (screen.HelpTopics is not { Count: > 0 } topics) return [];
        var candidates = help.Catalog
            .Where(article => topics.Contains(article.TopicKey, StringComparer.Ordinal) && article.Accesses.Contains(access))
            .ToArray();
        if (candidates.Length == 0) return [];

        var profile = await profiles.GetAsync(ct);
        if (profile.IsFailure) return [];
        var granted = access == Access.Platform
            ? profile.Value.EffectivePermissions.Platform
            : profile.Value.EffectivePermissions.Organization;

        var modules = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in candidates.Select(article => article.Module).OfType<string>().Distinct(StringComparer.Ordinal))
            if (await helpAvailability.IsAvailableAsync(module, ct)) modules.Add(module);

        var lang = culture.TwoLetterISOLanguageName.ToLowerInvariant();
        var titles = new List<string>(candidates.Length);
        foreach (var article in candidates)
        {
            if (!article.IsVisibleTo(access, granted, modules)) continue;
            if (article.Titles.TryGetValue(lang, out var title) || article.Titles.TryGetValue("es", out title))
            {
                if (!string.IsNullOrWhiteSpace(title) && !titles.Contains(title, StringComparer.Ordinal))
                    titles.Add(title);
            }
        }

        return titles;
    }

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
