using System.Globalization;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Valida y normaliza el contexto de pantalla de una consulta, verifica en vivo los permisos y módulos que abren cada pantalla
/// y proyecta las fuentes «Ver…» de las respuestas del Asistente.
/// </summary>
internal sealed class AssistantScreenContextPolicy(AssistantScreenCatalog screens, AssistantAccessPolicy access,
    IFeatureService features, IOptions<AssistantOptions> options)
{
    private const int MaxScreenKeyLength = 100;
    private const int MaxRecordTypeLength = 64;
    private const int MaxRecordIdLength = 128;

    internal bool IsWritesEnabled => options.Value.Context.WritesEnabled;

    /// <summary>
    /// Valida la forma del contexto y el tipo de registro contra el catálogo del acceso actual. Una pantalla desconocida o de otro
    /// acceso se descarta en silencio (sin revelar cuál fue); un tipo que no corresponde a la pantalla devuelve 400
    /// <see cref="AssistantErrors.ContextInvalid"/>. Con el interruptor apagado devuelve <c>null</c> sin escribir motor 6.
    /// </summary>
    internal Result<string?> PrepareInput(Access currentAccess, AssistantMessageContextInput? input)
    {
        if (input is null) return Result.Success<string?>(null);
        var screen = input.Screen?.Trim();
        if (!IsSafeKey(screen, MaxScreenKeyLength)) return AssistantErrors.ContextInvalid;

        AssistantMessageContextRecordResponse? record = null;
        if (input.Record is { } rawRecord)
        {
            var type = rawRecord.Type?.Trim();
            var id = rawRecord.Id?.Trim();
            var parentId = rawRecord.ParentId?.Trim();
            if (!IsSafeKey(type, MaxRecordTypeLength)
                || !IsSafeIdentifier(id)
                || (rawRecord.ParentId is not null && !IsSafeIdentifier(parentId)))
            {
                return AssistantErrors.ContextInvalid;
            }

            record = new AssistantMessageContextRecordResponse(type!, id!, parentId);
        }

        // Si la pantalla no existe en esta versión o es de otro acceso, continúa sin referencia sin revelar cuál fue.
        var entry = screens.FindByKey(currentAccess, screen!);
        if (entry is null) return Result.Success<string?>(null);

        if (record is not null
            && (entry.Screen.Record is null || !string.Equals(record.Type, entry.Screen.Record.Type, StringComparison.Ordinal)))
        {
            return AssistantErrors.ContextInvalid;
        }

        var normalized = new AssistantMessageContextResponse(
            entry.Screen.Key,
            record,
            input.Filtered == true ? true : null,
            input.Unsaved == true ? true : null);
        var json = AssistantMessageContextStorage.SerializeUser(normalized);
        if (Encoding.UTF8.GetByteCount(json) > AssistantMessageBase.MaxContextJsonBytes)
            return AssistantErrors.ContextInvalid;

        return IsWritesEnabled ? Result.Success<string?>(json) : Result.Success<string?>(null);
    }

    /// <summary>Si quien pregunta puede abrir esa pantalla ahora mismo (acceso, módulos y permisos).</summary>
    internal async Task<bool> CanOpenScreenAsync(AssistantScreen screen, CancellationToken ct)
    {
        foreach (var module in screen.Modules)
            if (!await features.IsEnabledAsync(module, ct)) return false;

        if (!await access.CanExecuteAsync(screen.Access, screen.Permissions, null, ct)) return false;
        if (screen.AnyOfPermissions is not { Count: > 0 } anyOf) return true;
        foreach (var permission in anyOf)
            if (await access.CanExecuteAsync(screen.Access, [permission], null, ct)) return true;
        return false;
    }

    /// <summary>Arma hasta tres enlaces «Ver…» desde las fuentes guardadas; <c>path</c> va solo si todavía puede ver la pantalla.</summary>
    internal async Task<IReadOnlyList<AssistantMessageSourceResponse>?> ProjectSourcesAsync(Access currentAccess,
        IReadOnlyList<AssistantStoredSource>? stored, CultureInfo culture, CancellationToken ct)
    {
        if (stored is not { Count: > 0 }) return null;
        var list = new List<AssistantMessageSourceResponse>(Math.Min(stored.Count, AssistantTechnicalLimits.MaxMessageSources));
        foreach (var source in stored.Take(AssistantTechnicalLimits.MaxMessageSources))
        {
            var entry = screens.FindByKey(currentAccess, source.Screen);
            if (entry is null) continue;
            var name = AssistantScreenCatalog.DisplayName(entry, culture);
            var label = FormatViewLabel(name, culture);
            var path = await CanOpenScreenAsync(entry.Screen, ct)
                ? BuildPath(entry.Screen.Route, source.Id, source.ParentId)
                : null;
            list.Add(new AssistantMessageSourceResponse(entry.Screen.Key, label, path));
        }

        return list.Count > 0 ? list : null;
    }

    internal string? ScreenDisplayName(Access currentAccess, string screenKey, CultureInfo culture) =>
        screens.FindByKey(currentAccess, screenKey) is { } entry
            ? AssistantScreenCatalog.DisplayName(entry, culture)
            : null;

    internal static string? BuildPath(string template, string? id, string? parentId)
    {
        var route = template;
        if (route.Contains("{parentId}", StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(parentId)) return null;
            route = route.Replace("{parentId}", Uri.EscapeDataString(parentId), StringComparison.Ordinal);
        }

        if (route.Contains("{id}", StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            route = route.Replace("{id}", Uri.EscapeDataString(id), StringComparison.Ordinal);
        }

        return route.Contains('{', StringComparison.Ordinal) ? null : route;
    }

    private static string FormatViewLabel(string screenName, CultureInfo culture)
    {
        var template = AssistantTexts.ResourceManager.GetString("Source.ViewLabel", culture) ?? "Ver {0}";
        var formattedName = culture.TwoLetterISOLanguageName.Equals("es", StringComparison.OrdinalIgnoreCase)
            && screenName.Length > 1
            && char.IsUpper(screenName[0])
            && char.IsLower(screenName[1])
            && !screenName.StartsWith("WhatsApp", StringComparison.Ordinal)
            ? char.ToLower(screenName[0], culture) + screenName[1..]
            : screenName;
        return template.Replace("{0}", formattedName, StringComparison.Ordinal);
    }

    private static bool IsSafeKey(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength) return false;
        foreach (var ch in value)
            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('.' or '-' or '_')) return false;
        return true;
    }

    private static bool IsSafeIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxRecordIdLength) return false;
        foreach (var ch in value)
            if (char.IsControl(ch) || char.IsWhiteSpace(ch)) return false;
        return true;
    }
}
