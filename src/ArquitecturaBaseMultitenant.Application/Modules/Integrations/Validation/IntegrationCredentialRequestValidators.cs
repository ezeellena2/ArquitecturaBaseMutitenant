using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Validation;

internal sealed class ListIntegrationCredentialsRequestValidator : PagedRequestValidator<ListIntegrationCredentialsRequest>
{
    public ListIntegrationCredentialsRequestValidator() : base([])
    {
        RuleFor(request => request.Status).IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}

internal sealed class ListIntegrationCompaniesRequestValidator() : PagedRequestValidator<ListIntegrationCompaniesRequest>([]);

internal sealed class ListIntegrationRolesRequestValidator : PagedRequestValidator<ListIntegrationRolesRequest>
{
    public ListIntegrationRolesRequestValidator() : base([])
    {
        RuleFor(request => request.CompanyId).NotEqual(Guid.Empty).WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}

internal sealed class CreateIntegrationCredentialRequestValidator : AbstractValidator<CreateIntegrationCredentialRequest>
{
    public CreateIntegrationCredentialRequestValidator()
    {
        RuleFor(request => request.Name).Required().MaxLength(IntegrationCredential.NameMaxLength);
        RuleFor(request => request.Description).Description();
        RuleFor(request => request.Roles).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleForEach(request => request.Roles).NotNull().WithMessage(_ => ValidationTexts.Required)
            .SetValidator(new IntegrationCredentialRoleInputValidator());
        RuleFor(request => request.ExpiresInDays).CredentialExpiry();
    }
}

internal sealed class UpdateIntegrationCredentialRequestValidator : AbstractValidator<UpdateIntegrationCredentialRequest>
{
    public UpdateIntegrationCredentialRequestValidator()
    {
        RuleFor(request => request.Name).Required().MaxLength(IntegrationCredential.NameMaxLength);
        RuleFor(request => request.Description).Description();
        RuleFor(request => request.Roles).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleForEach(request => request.Roles).NotNull().WithMessage(_ => ValidationTexts.Required)
            .SetValidator(new IntegrationCredentialRoleInputValidator());
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}

internal sealed class RotateIntegrationCredentialRequestValidator : AbstractValidator<RotateIntegrationCredentialRequest>
{
    public RotateIntegrationCredentialRequestValidator()
    {
        RuleFor(request => request.ExpiresInDays).CredentialExpiry();
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}

internal sealed class RevokeIntegrationCredentialRequestValidator : AbstractValidator<RevokeIntegrationCredentialRequest>
{
    public RevokeIntegrationCredentialRequestValidator()
    {
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}

internal sealed class IntegrationCredentialRoleInputValidator : AbstractValidator<IntegrationCredentialRoleInput>
{
    public IntegrationCredentialRoleInputValidator()
    {
        RuleFor(role => role.RoleId).Required().NotEqual(Guid.Empty).WithMessage(_ => ValidationTexts.Required);
        RuleFor(role => role.CompanyId).NotEqual(Guid.Empty).WithMessage(_ => ValidationTexts.FilterInvalid);
    }
}

internal static class IntegrationCredentialValidationRules
{
    public static void CredentialExpiry<T>(this IRuleBuilder<T, int?> rule) =>
        rule.Must(days => days is 30 or 90 or 180 or 365).WithMessage(_ => ValidationTexts.FilterInvalid);
}
