using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>El punto que informó el dispositivo, con precisión opcional en metros.</summary>
public sealed record StructuredRecordLocation(decimal Latitude, decimal Longitude,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? AccuracyMeters = null)
{
    public const int MaxAccuracyMeters = 100_000;

    public static StructuredRecordLocation? Create(decimal latitude, decimal longitude, decimal? accuracyMeters = null) =>
        latitude is < -90m or > 90m || longitude is < -180m or > 180m || accuracyMeters is < 0m or > MaxAccuracyMeters
            ? null
            : new(Round(latitude), Round(longitude), accuracyMeters is { } accuracy ? Round(accuracy) : null);

    public static StructuredRecordLocation? Read(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return null;
        decimal? latitude = null;
        decimal? longitude = null;
        decimal? accuracy = null;
        foreach (var property in value.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetDecimal(out var number)) return null;
            switch (property.Name)
            {
                case "latitude" when latitude is null: latitude = number; break;
                case "longitude" when longitude is null: longitude = number; break;
                case "accuracyMeters" when accuracy is null: accuracy = number; break;
                default: return null;
            }
        }

        return latitude is { } lat && longitude is { } lng ? Create(lat, lng, accuracy) : null;
    }

    public static StructuredRecordLocation? Read(string? json)
    {
        if (json is null) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return Read(document.RootElement);
        }
        catch (JsonException) { return null; }
    }

    private static decimal Round(decimal value) => Math.Round(value, 6, MidpointRounding.AwayFromZero);

    public override string ToString() => nameof(StructuredRecordLocation);
}
