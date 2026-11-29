using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Validation.OrganizationUsers;
using FluentValidation;
using FluentValidation.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OrganizationUsers;

/// <summary>
/// Los roles y las empresas valen igual al invitar y al editar a una persona, con los mismos nombres de campo que lee el
/// formulario.
/// </summary>
public sealed class OrganizationUserValidationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Invite_and_update_report_missing_roles_and_companies_on_the_same_fields()
    {
        var invite = await new InviteOrganizationUserRequestValidator().ValidateAsync(
            new InviteOrganizationUserRequest("ana@example.com", null, null), Ct);
        var update = await new UpdateOrganizationUserRequestValidator().ValidateAsync(
            new UpdateOrganizationUserRequest(Guid.NewGuid(), null, null, 1), Ct);

        Assert.Equal(["Companies", "RoleIds"], Fields(invite));
        Assert.Equal(["Companies", "RoleIds"], Fields(update));
    }

    [Fact]
    public async Task Empty_ids_and_a_repeated_company_are_reported_inside_each_list()
    {
        var company = Guid.NewGuid();
        IReadOnlyCollection<InviteCompanyRolesRequest> companies =
            [new(company, [Guid.Empty]), new(company, null), new(Guid.Empty, [])];

        var invite = await Validate(new InviteOrganizationUserRequestValidator(),
            new InviteOrganizationUserRequest("ana@example.com", [Guid.Empty], companies));
        var update = await Validate(new UpdateOrganizationUserRequestValidator(),
            new UpdateOrganizationUserRequest(Guid.NewGuid(), [Guid.Empty], companies, 1));

        string[] expected = ["Companies", "Companies[0].RoleIds[0]", "Companies[1].RoleIds", "Companies[2].CompanyId", "RoleIds[0]"];
        Assert.Equal(expected, Fields(invite));
        Assert.Equal(expected, Fields(update));
        Assert.All(invite.Errors.Concat(update.Errors), error => Assert.Equal(ValidationTexts.Required, error.ErrorMessage));
    }

    [Fact]
    public async Task Distinct_companies_with_their_roles_are_valid()
    {
        IReadOnlyCollection<InviteCompanyRolesRequest> companies = [new(Guid.NewGuid(), [Guid.NewGuid()]), new(Guid.NewGuid(), [])];

        Assert.True((await new InviteOrganizationUserRequestValidator().ValidateAsync(
            new InviteOrganizationUserRequest("ana@example.com", [Guid.NewGuid()], companies), Ct)).IsValid);
        Assert.True((await new UpdateOrganizationUserRequestValidator().ValidateAsync(
            new UpdateOrganizationUserRequest(Guid.NewGuid(), [], companies, 1), Ct)).IsValid);
    }

    private static Task<ValidationResult> Validate<T>(IValidator<T> validator, T request) => validator.ValidateAsync(request, Ct);

    private static string[] Fields(ValidationResult result) =>
        [.. result.Errors.Select(error => error.PropertyName).Distinct().Order(StringComparer.Ordinal)];
}
