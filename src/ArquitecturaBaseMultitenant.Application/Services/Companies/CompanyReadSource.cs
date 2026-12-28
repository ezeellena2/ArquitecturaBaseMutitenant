using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Companies;

/// <summary>
/// Las lecturas de Empresas (ADR 0074): las empresas, la ficha de una empresa y las personas de una, con el mismo
/// <see cref="ICompanyService"/> y <see cref="ICompanyMembershipService"/> de sus pantallas. La empresa de <c>companyId</c> la
/// autoriza el invocador. Las proyecciones nunca exponen identificación fiscal ni teléfonos.
/// </summary>
internal sealed class CompanyReadSource(ICompanyService companies, ICompanyMembershipService members) : IReadCapabilitySource
{
    internal const string Companies = "org_companies";
    internal const string Company = "org_company";
    internal const string Members = "org_company_members";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Companies, 1, Access.Business, [Permissions.Companies.Read], null,
            [new("status", "string", Values: Enum.GetNames<CompanyStatus>()), new("search", "string"), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/companies/paged"],
            Screen = "business.companies",
        },
        new(Company, 1, Access.Business, [], null, [new("companyId", "uuid", true)],
            AnyOfPermissions: [Permissions.Companies.Read, Permissions.Company.Members.Read])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/companies/{companyId}"],
            Screen = "business.companies.detail",
        },
        new(Members, 1, Access.Business, [Permissions.Company.Members.Read], null,
            [new("companyId", "uuid", true), new("status", "string", Values: Enum.GetNames<CompanyMemberState>()), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/companies/{companyId}/members/paged"],
            Screen = "business.companies.detail",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        return capability.Key switch
        {
            Companies => await ExecuteCompaniesAsync(arguments, cancellationToken),
            Company => await ExecuteCompanyAsync(arguments, cancellationToken),
            Members => await ExecuteMembersAsync(arguments, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Companies capability."),
        };
    }

    private async Task<Result<CapabilityData>> ExecuteCompaniesAsync(CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        var list = await companies.ListAsync(new ListCompaniesRequest
        {
            Status = arguments.EnumValue<CompanyStatus>("status"),
            Search = arguments.Text("search"),
            Page = arguments.Page,
            PageSize = arguments.PageSize,
        }, cancellationToken);
        if (list.IsFailure) return list.Error;
        return CapabilityValue.Of(list.Value, new CapabilityAssistantProjection(new
        {
            Items = list.Value.Items.Take(CapabilityLimits.PageRows).Select(row => new
            {
                row.Id,
                row.Name,
                Status = row.Status.ToString(),
                row.MemberCount,
                row.TimeZoneId,
            }).ToArray(),
            list.Value.TotalCount,
            list.Value.HasNext,
            Partial = false,
        }, Array.Empty<CapabilitySubject>()));
    }

    private async Task<Result<CapabilityData>> ExecuteCompanyAsync(CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        var company = await companies.GetAsync(arguments.Id("companyId")!.Value, cancellationToken);
        if (company.IsFailure) return company.Error;
        return CapabilityValue.Of(company.Value, new CapabilityAssistantProjection(new
        {
            company.Value.Id,
            company.Value.Name,
            Status = company.Value.Status.ToString(),
            company.Value.MemberCount,
            company.Value.TimeZoneId,
            company.Value.CreatedAtUtc,
            Partial = false,
        }, Array.Empty<CapabilitySubject>()));
    }

    private async Task<Result<CapabilityData>> ExecuteMembersAsync(CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        var page = await members.ListAsync(arguments.Id("companyId")!.Value, new ListCompanyMembersRequest
        {
            State = arguments.EnumValue<CompanyMemberState>("status"),
            Page = arguments.Page,
            PageSize = arguments.PageSize,
        }, cancellationToken);
        if (page.IsFailure) return page.Error;
        var rows = page.Value.Items.Take(CapabilityLimits.PageRows).ToArray();
        return CapabilityValue.Of(page.Value, new CapabilityAssistantProjection(new
        {
            Items = rows.Select(row => new
            {
                row.MemberId,
                DisplayName = PhoneNamePolicy.VisibleBesideEmail(row.DisplayName, row.Email?.DisplayValue),
                InvitedByPhone = row.State is CompanyMemberState.Invited or CompanyMemberState.Expired
                    && PhoneNamePolicy.IsPhone(row.DisplayName) ? true : (bool?)null,
                Email = row.Email?.DisplayValue,
                State = row.State.ToString(),
                // Los que tiene en esta empresa, que es la que se pidió.
                Roles = row.Roles.Select(role => new { role.Id, role.Name }).ToArray(),
            }).ToArray(),
            page.Value.TotalCount,
            page.Value.HasNext,
            Partial = false,
        }, [.. rows.SelectMany(SubjectsOf)]));
    }

    private static IEnumerable<CapabilitySubject> SubjectsOf(CompanyMemberResponse row)
    {
        var email = row.Email?.DisplayValue;
        var name = PhoneNamePolicy.Visible(row.DisplayName);
        if (row.UserId is { } accountId)
            yield return CapabilitySubject.Account(accountId, name, email);
        if (row.UserId is null || row.State is CompanyMemberState.Invited or CompanyMemberState.Expired)
            yield return CapabilitySubject.Member(row.MemberId, name, email);
    }
}
