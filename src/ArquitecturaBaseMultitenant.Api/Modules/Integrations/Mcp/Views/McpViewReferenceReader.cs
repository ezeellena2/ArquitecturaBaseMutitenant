using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>
/// Los datos de referencia que necesita la vista para escribir fechas, números y montos: no llama a la API, así que viajan con la
/// revisión. Solo los de la cultura del pedido y los que usan los campos de la acción.
/// </summary>
internal sealed class McpViewReferenceReader(IReferenceDataService reference)
{
    internal async Task<ReferenceDataResponse?> ReadAsync(AssistantActionView view, CancellationToken ct)
    {
        var read = await reference.GetAllAsync(CultureInfo.CurrentUICulture.Name, ct);
        if (read.IsFailure) return null;
        var all = read.Value;
        var types = (view.Proposal?.Fields ?? []).SelectMany(field => (field.ItemFields ?? []).Prepend(field)).Select(field => field.Type)
            .ToHashSet(StringComparer.Ordinal);
        bool Uses(AssistantActionFieldType type) => types.Contains(AssistantActionViewBuilder.TypeOf(type)!);

        CultureReferenceItem[] cultures = [.. all.Cultures.Where(culture => culture.Code == all.Culture || culture.IsDefault)];
        var home = all.Countries.Where(country => cultures.Any(culture => culture.CountryCode == country.Code)).ToArray();
        return new ReferenceDataResponse(all.Culture,
            [.. all.Currencies.Where(currency => Uses(AssistantActionFieldType.Money) ? currency.IsEnabled : home.Any(country => country.DefaultCurrencyCode == currency.Code))],
            [.. all.Countries.Where(country => home.Contains(country) || (country.IsEnabled && Uses(AssistantActionFieldType.Phone)))],
            [.. all.TimeZones.Where(zone => home.Any(country => country.DefaultTimeZoneId == zone.Id))],
            cultures,
            Uses(AssistantActionFieldType.TaxId) ? [.. all.TaxIdTypes.Where(type => type.IsEnabled)] : []);
    }
}
