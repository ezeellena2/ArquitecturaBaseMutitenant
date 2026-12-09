using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Domain.Integrations;

public enum IntegrationCredentialStatus
{
    [JsonStringEnumMemberName("active")] Active,
    [JsonStringEnumMemberName("expired")] Expired,
    [JsonStringEnumMemberName("revoked")] Revoked,
}
