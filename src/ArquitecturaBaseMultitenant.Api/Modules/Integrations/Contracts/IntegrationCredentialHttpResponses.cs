using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Contracts;

public sealed record IntegrationCredentialRole(Guid RoleId, string RoleName, Guid? CompanyId, string? CompanyName);

[HttpContractSchemaName("IntegrationCredentialRow")]
public sealed record IntegrationCredentialRowHttpResponse(Guid Id, string Name, string Prefix, string Last4,
    IntegrationCredentialStatus Status, DateTime ExpiresAtUtc, DateTime? LastUsedAtUtc,
    IReadOnlyList<IntegrationCredentialRole> Roles, uint Version);

public sealed record IntegrationCredentialCreator(IntegrationCredentialCreatorKind Kind, string Name);

[HttpContractSchemaName("IntegrationCredentialDetail")]
public record IntegrationCredentialDetailHttpResponse(Guid Id, string Name, string Prefix, string Last4,
    IntegrationCredentialStatus Status, DateTime ExpiresAtUtc, DateTime? LastUsedAtUtc,
    IReadOnlyList<IntegrationCredentialRole> Roles, uint Version, string? Description,
    DateTime CreatedAtUtc, IntegrationCredentialCreator CreatedBy, DateTime? RevokedAtUtc);

[HttpContractSchemaName("IntegrationCredentialCreated")]
public sealed record IntegrationCredentialCreatedHttpResponse(Guid Id, string Name, string Prefix, string Last4,
    IntegrationCredentialStatus Status, DateTime ExpiresAtUtc, DateTime? LastUsedAtUtc,
    IReadOnlyList<IntegrationCredentialRole> Roles, uint Version, string? Description,
    DateTime CreatedAtUtc, IntegrationCredentialCreator CreatedBy, DateTime? RevokedAtUtc, string Secret)
    : IntegrationCredentialDetailHttpResponse(Id, Name, Prefix, Last4, Status, ExpiresAtUtc, LastUsedAtUtc, Roles, Version,
        Description, CreatedAtUtc, CreatedBy, RevokedAtUtc)
{
    // Los records imprimen sus propiedades por defecto. El secreto no debe salir del cuerpo HTTP.
    public override string ToString() => nameof(IntegrationCredentialCreatedHttpResponse);
}

[HttpContractSchemaName("IntegrationFeedbackRow")]
public sealed record IntegrationFeedbackRowHttpResponse(Guid Id, IntegrationFeedbackKind Kind, string? Tool, string Detail,
    string? TraceId, DateTime CreatedAtUtc)
{
    public override string ToString() => nameof(IntegrationFeedbackRowHttpResponse);
}

[HttpContractSchemaName("IntegrationCompanyOption")]
public sealed record IntegrationCompanyOptionHttpResponse(Guid Id, string Name);

[HttpContractSchemaName("IntegrationRoleOption")]
public sealed record IntegrationRoleOptionHttpResponse(Guid Id, string Name);
