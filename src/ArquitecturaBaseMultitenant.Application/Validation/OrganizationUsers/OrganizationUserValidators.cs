using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.OrganizationUsers;

internal sealed class ListOrganizationUsersRequestValidator : PagedRequestValidator<ListOrganizationUsersRequest>
{
    public ListOrganizationUsersRequestValidator() : base(ListOrganizationUsersRequest.SortableFields)
    {
        RuleFor(request => request.State).Must(state => state is null || Enum.IsDefined(state.Value))
            .WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.CompanyId).Must(id => id is null || id != Guid.Empty)
            .WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.RoleId).Must(id => id is null || id != Guid.Empty)
            .WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request).Must(request => !(request.WithoutCompany && request.CompanyId is not null))
            .WithMessage(_ => ValidationTexts.Required);
    }
}

internal sealed class InviteOrganizationUserRequestValidator : AbstractValidator<InviteOrganizationUserRequest>
{
    public InviteOrganizationUserRequestValidator()
    {
        RuleFor(request => request.Email).ValidEmail();
        this.OrganizationAndCompanyRoles(request => request.RoleIds, request => request.Companies);
    }
}

internal sealed class UpdateOrganizationUserRequestValidator : AbstractValidator<UpdateOrganizationUserRequest>
{
    public UpdateOrganizationUserRequestValidator()
    {
        RuleFor(request => request.MemberId).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        this.OrganizationAndCompanyRoles(request => request.RoleIds, request => request.Companies);
    }
}

internal sealed class ChangeOrganizationUserStatusRequestValidator : AbstractValidator<ChangeOrganizationUserStatusRequest>
{
    public ChangeOrganizationUserStatusRequestValidator()
    {
        RuleFor(request => request.MemberId).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.IsActive).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
    }
}

/// <summary>
/// Los roles de la organización y los de cada empresa, iguales al invitar y al editar a una persona: cada id presente y
/// cada empresa una sola vez. Recibe <c>Expression</c>, por eso es <c>internal</c> (<c>ApplicationPublicApiTests</c>), como
/// <c>ValidationRules.ContactEmailOrPhone</c>.
/// </summary>
internal static class OrganizationUserAccessRules
{
    internal static void OrganizationAndCompanyRoles<T>(this AbstractValidator<T> validator,
        Expression<Func<T, IEnumerable<Guid>?>> roleIds,
        Expression<Func<T, IEnumerable<InviteCompanyRolesRequest>?>> companies)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(roleIds);
        ArgumentNullException.ThrowIfNull(companies);

        validator.RuleFor(roleIds).NotNull().WithMessage(_ => ValidationTexts.Required);
        validator.RuleForEach(roleIds).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        validator.RuleFor(companies).NotNull().WithMessage(_ => ValidationTexts.Required);
        validator.RuleForEach(companies).ChildRules(company =>
        {
            company.RuleFor(item => item.CompanyId).NotEmpty().WithMessage(_ => ValidationTexts.Required);
            company.RuleFor(item => item.RoleIds).NotNull().WithMessage(_ => ValidationTexts.Required);
            company.RuleForEach(item => item.RoleIds).NotEmpty().WithMessage(_ => ValidationTexts.Required);
        });
        validator.RuleFor(companies).Must(items => items is null
            || items.Select(item => item.CompanyId).Distinct().Count() == items.Count())
            .WithMessage(_ => ValidationTexts.Required);
    }
}
