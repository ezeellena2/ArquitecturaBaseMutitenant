using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Domain.Integrations;

public enum IntegrationFeedbackKind
{
    [JsonStringEnumMemberName("missing")] Missing,
    [JsonStringEnumMemberName("unexpected")] Unexpected,
    [JsonStringEnumMemberName("error")] Error,
    [JsonStringEnumMemberName("unclear")] Unclear,
    [JsonStringEnumMemberName("other")] Other,
}
