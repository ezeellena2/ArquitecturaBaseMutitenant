using ArquitecturaBaseMultitenant.Api.Contracts.Platform;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Integrations;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Integrations;

internal static class IntegrationCredentialHttpModels
{
    internal static ListIntegrationCredentialsRequest ToModel(this IntegrationCredentialListHttpQuery query) => new()
    {
        Page = query.Page ?? PagedRequest.DefaultPage,
        PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
        Search = query.Search,
        Status = query.Status,
    };

    internal static ListIntegrationCredentialsRequest ToModel(this PlatformIntegrationCredentialListHttpQuery query) => new()
    {
        Page = query.Page ?? PagedRequest.DefaultPage,
        PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
        Status = query.Status,
    };

    internal static ListIntegrationCompaniesRequest ToModel(this IntegrationCompanyListHttpQuery query) => new()
    {
        Page = query.Page ?? PagedRequest.DefaultPage,
        PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
        Search = query.Search,
    };

    internal static ListIntegrationRolesRequest ToModel(this IntegrationRoleListHttpQuery query) => new()
    {
        Page = query.Page ?? PagedRequest.DefaultPage,
        PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
        Search = query.Search,
        CompanyId = query.CompanyId,
    };

    internal static CreateIntegrationCredentialRequest ToModel(this CreateIntegrationCredentialHttpRequest request) =>
        new(request.Name, request.Description, ToRoles(request.Roles), request.ExpiresInDays);

    internal static CreateIntegrationCredentialRequest ToModel(this CreatePlatformIntegrationCredentialHttpRequest request) =>
        new(request.Name, request.Description, ToRoles(request.Roles), request.ExpiresInDays);

    internal static UpdateIntegrationCredentialRequest ToModel(this UpdateIntegrationCredentialHttpRequest request, Guid id) =>
        new(id, request.Name, request.Description, ToRoles(request.Roles), request.Version);

    internal static IntegrationCredentialRow ToContract(Application.Models.Integrations.IntegrationCredentialRow row) =>
        new(row.Id, row.Name, row.Prefix, row.Last4, row.Status, row.ExpiresAtUtc, row.LastUsedAtUtc, ToRoles(row), row.Version);

    internal static IntegrationCredentialDetail ToContract(IntegrationCredentialResponse value)
    {
        var row = value.Credential;
        return new(row.Id, row.Name, row.Prefix, row.Last4, row.Status, row.ExpiresAtUtc, row.LastUsedAtUtc, ToRoles(row),
            row.Version, row.Description, row.CreatedAtUtc, new IntegrationCredentialCreator(row.CreatorKind, value.CreatorName),
            row.RevokedAtUtc);
    }

    internal static IntegrationCredentialCreated ToContract(IssuedIntegrationCredentialResponse value)
    {
        var row = ToContract(value.Credential);
        return new(row.Id, row.Name, row.Prefix, row.Last4, row.Status, row.ExpiresAtUtc, row.LastUsedAtUtc, row.Roles,
            row.Version, row.Description, row.CreatedAtUtc, row.CreatedBy, row.RevokedAtUtc, value.Secret);
    }

    internal static Result<IntegrationCredentialCreated> ToContract(Result<IssuedIntegrationCredentialResponse> value) =>
        value.IsSuccess ? ToContract(value.Value) : value.Error;

    internal static IntegrationCompanyOption ToContract(IntegrationCompanyOptionRow option) => new(option.Id, option.Name);

    internal static IntegrationRoleOption ToContract(IntegrationRoleOptionRow option) =>
        new(option.Id, RoleTexts.Name(option.Name));

    private static IReadOnlyList<IntegrationCredentialRole> ToRoles(Application.Models.Integrations.IntegrationCredentialRow row) =>
        [.. row.Roles.Select(role => new IntegrationCredentialRole(role.RoleId, RoleTexts.Name(role.RoleName),
            role.CompanyId, role.CompanyName))];

    private static IntegrationCredentialRoleInput[]? ToRoles(IReadOnlyList<IntegrationCredentialRoleHttpInput>? roles) =>
        roles?.Select(role => role is null ? null! : new IntegrationCredentialRoleInput(role.RoleId, role.CompanyId)).ToArray();
}
