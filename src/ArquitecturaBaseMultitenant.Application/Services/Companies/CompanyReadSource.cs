using System.Resources;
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
/// Las lecturas de Empresas (ADR 0074): las empresas y las personas de una, con el mismo <see cref="ICompanyService"/> y
/// <see cref="ICompanyMembershipService"/> de sus pantallas. La empresa de <c>companyId</c> la autoriza el invocador.
/// </summary>
internal sealed class CompanyReadSource(ICompanyService companies, ICompanyMembershipService members) : IReadCapabilitySource
{
    internal const string Companies = "org_companies";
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
        switch (capability.Key)
        {
            case Companies:
                var list = await companies.ListAsync(new ListCompaniesRequest
                {
                    Status = arguments.EnumValue<CompanyStatus>("status"),
                    Search = arguments.Text("search"),
                    Page = arguments.Page,
                    PageSize = arguments.PageSize,
                }, cancellationToken);
                return list.IsFailure ? list.Error : CapabilityValue.Of(list.Value);
            case Members:
                var page = await members.ListAsync(arguments.Id("companyId")!.Value, new ListCompanyMembersRequest
                {
                    State = arguments.EnumValue<CompanyMemberState>("status"),
                    Page = arguments.Page,
                    PageSize = arguments.PageSize,
                }, cancellationToken);
                return page.IsFailure ? page.Error : CapabilityValue.Of(page.Value);
            default:
                throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Companies capability.");
        }
    }
}
