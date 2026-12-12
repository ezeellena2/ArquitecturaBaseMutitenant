using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static class WhatsAppConfigurationActionPolicy
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
    private const string TargetField = "target";

    internal static Error? TargetError(AssistantActionDraft draft, Guid? activeOrganizationId, string resource)
    {
        if (activeOrganizationId is not { } id || draft.CompanyId is not null)
            return draft.RequireExactReferences ? TenantErrors.NotFound : AssistantActionInputs.Invalid(TargetField, TenantErrors.NotFoundCode);
        if (draft.RequireExactReferences) return draft.TargetId == id ? null : TenantErrors.NotFound;
        if (draft.TargetId is null && AssistantActionInputs.IsWritten(draft.Target) && Labels(resource).Any(label => AssistantActionInputs.Same(label, draft.Target)))
            return null;
        return AssistantActionInputs.Invalid(TargetField, TenantErrors.NotFoundCode);
    }

    internal static string Label(string actionKey, string key) => WhatsAppTexts.Get($"Action.{actionKey}.{key}");

    internal static IReadOnlyList<AssistantActionChoiceRow> Choices<T>(string actionKey) where T : struct, Enum =>
        Enum.GetValues<T>().Select(value => new AssistantActionChoiceRow(value.ToString(), Label(actionKey, "Option." + value))).ToArray();

    internal static (T Item, string? Doubt)? Match<T>(string actionKey, JsonElement written, bool requireExact) where T : struct, Enum =>
        written.ValueKind == JsonValueKind.String && AssistantActionInputs.IsWritten(written.GetString())
            ? AssistantActionInputs.Match(Enum.GetValues<T>(),
                item => [item.ToString(), .. Labels($"Action.{actionKey}.Option.{item}")], written.GetString()!, requireExact)
            : null;

    internal static T? EnumOf<T>(JsonElement? value) where T : struct, Enum =>
        value is { ValueKind: JsonValueKind.String } text && Enum.TryParse<T>(text.GetString(), out var parsed)
            && Enum.IsDefined(parsed) && string.Equals(parsed.ToString(), text.GetString(), StringComparison.Ordinal)
            ? parsed : null;

    // La versión expuesta por la propuesta detecta cambios en cualquiera de las dos filas. El PUT sigue verificando ambos xmin.
    internal static uint LaterVersion(uint first, uint second) =>
        second == 0 || first != 0 && unchecked((int)(first - second)) >= 0 ? first : second;

    private static string[] Labels(string resource) =>
        [WhatsAppTexts.ResourceManager.GetString(resource, CultureInfo.InvariantCulture)!, WhatsAppTexts.ResourceManager.GetString(resource, English)!];
}
