using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Resuelve los mismos siete campos en la vista previa y en la edición parcial sin confundir ausencia con automático.</summary>
internal static class OrganizationBrandProposalResolver
{
    internal const string Font = "font";
    private const string Automatic = "auto";

    internal static IReadOnlyList<AssistantActionField> Fields { get; } =
    [
        Color("primary"), Color("menu"), Color("menuAccent"), Color("topBar"), Color("header"), Color("alternateRow"),
        new() { Name = Font, Type = AssistantActionFieldType.Choice },
    ];

    internal static string FontName(string key) =>
        ActionTexts.ResourceManager.GetString("Action.brand.edit@1.Field.font." + key, System.Globalization.CultureInfo.CurrentUICulture) ?? key;

    private static AssistantActionField Color(string name) =>
        new() { Name = name, Type = AssistantActionFieldType.Text, MaxLength = BrandColor.Length };

    internal static Result<IReadOnlyList<AssistantActionResolvedValue>> Resolve(IEnumerable<AssistantActionInput> inputs)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var values = new List<AssistantActionResolvedValue>();
        foreach (var input in inputs)
        {
            var field = Fields.SingleOrDefault(entry => entry.Name == input.Field);
            if (field is null || !seen.Add(input.Field) || !field.Accepts(input.Value))
                return AssistantActionInputs.Invalid(field?.Name ?? "primary", ValidationError.ErrorCode);

            var text = input.Value.GetString()!;
            string canonical;
            if (input.Field == Font)
            {
                var match = AssistantActionInputs.Match(BrandFont.AllKeys, key => [key, FontName(key)], text, requireExact: true);
                if (match is null) return AssistantActionInputs.Invalid(Font, BrandErrors.FontUnknownCode);
                canonical = match.Value.Item;
            }
            else if (AssistantActionInputs.Same(text, Automatic)) canonical = Automatic;
            else
            {
                var color = BrandColor.Create(text);
                if (color.IsFailure) return AssistantActionInputs.Invalid(input.Field, color.Error.Code);
                canonical = color.Value.Value;
            }
            values.Add(new(input.Field, input.Value, JsonSerializer.SerializeToElement(canonical), null));
        }

        if (values.Count == 0) return AssistantActionInputs.Invalid("primary", ValidationError.ErrorCode);
        return Result.Success<IReadOnlyList<AssistantActionResolvedValue>>(values);
    }

    internal static UpdateOrganizationBrandRequest Apply(IReadOnlyList<AssistantActionResolvedValue> values,
        OrganizationBrandColorsResponse? current, string? font, uint? version)
    {
        var changes = values.ToDictionary(value => value.Field, value => value.Resolved!.Value.GetString()!, StringComparer.Ordinal);
        string? Pick(string field, string? previous) =>
            changes.TryGetValue(field, out var next) ? next == Automatic ? null : next : previous;

        return new(new OrganizationBrandColorsResponse(Pick("primary", current?.Primary), Pick("menu", current?.Menu),
            Pick("menuAccent", current?.MenuAccent), Pick("topBar", current?.TopBar), Pick("header", current?.Header),
            Pick("alternateRow", current?.AlternateRow)), changes.GetValueOrDefault(Font, font ?? BrandFont.InterKey), version);
    }
}
