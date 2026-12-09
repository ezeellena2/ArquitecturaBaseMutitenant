using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Contracts;

public sealed record IntegrationCredentialRole(Guid RoleId, string RoleName, Guid? CompanyId, string? CompanyName);

public sealed record IntegrationCredentialRow(Guid Id, string Name, string Prefix, string Last4,
    IntegrationCredentialStatus Status, DateTime ExpiresAtUtc, DateTime? LastUsedAtUtc,
    IReadOnlyList<IntegrationCredentialRole> Roles, uint Version);

public sealed record IntegrationCredentialCreator(IntegrationCredentialCreatorKind Kind, string Name);

public record IntegrationCredentialDetail(Guid Id, string Name, string Prefix, string Last4,
    IntegrationCredentialStatus Status, DateTime ExpiresAtUtc, DateTime? LastUsedAtUtc,
    IReadOnlyList<IntegrationCredentialRole> Roles, uint Version, string? Description,
    DateTime CreatedAtUtc, IntegrationCredentialCreator CreatedBy, DateTime? RevokedAtUtc);

public sealed record IntegrationCredentialCreated(Guid Id, string Name, string Prefix, string Last4,
    IntegrationCredentialStatus Status, DateTime ExpiresAtUtc, DateTime? LastUsedAtUtc,
    IReadOnlyList<IntegrationCredentialRole> Roles, uint Version, string? Description,
    DateTime CreatedAtUtc, IntegrationCredentialCreator CreatedBy, DateTime? RevokedAtUtc, string Secret)
    : IntegrationCredentialDetail(Id, Name, Prefix, Last4, Status, ExpiresAtUtc, LastUsedAtUtc, Roles, Version,
        Description, CreatedAtUtc, CreatedBy, RevokedAtUtc)
{
    // Los records imprimen sus propiedades por defecto. El secreto no debe salir del cuerpo HTTP.
    public override string ToString() => nameof(IntegrationCredentialCreated);
}

public sealed record IntegrationFeedbackRow(Guid Id, IntegrationFeedbackKind Kind, string? Tool, string Detail,
    string? TraceId, DateTime CreatedAtUtc)
{
    public override string ToString() => nameof(IntegrationFeedbackRow);
}

public sealed record IntegrationCompanyOption(Guid Id, string Name);

public sealed record IntegrationRoleOption(Guid Id, string Name);
