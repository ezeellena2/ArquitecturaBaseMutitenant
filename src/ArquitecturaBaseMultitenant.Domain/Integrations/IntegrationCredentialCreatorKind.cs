using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Domain.Integrations;

public enum IntegrationCredentialCreatorKind
{
    [JsonStringEnumMemberName("user")] User,
    [JsonStringEnumMemberName("platformOperator")] PlatformOperator,
}
