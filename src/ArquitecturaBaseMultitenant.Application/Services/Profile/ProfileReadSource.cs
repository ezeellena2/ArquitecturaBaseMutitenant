using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Profile;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Profile;

/// <summary>
/// Las lecturas de la cuenta de quien pregunta como persona (ADR 0074): su cuenta, con los métodos de ingreso enmascarados y si
/// hoy sirven para entrar, y sus organizaciones, con el mismo <see cref="IProfileService"/> y
/// <see cref="IAccountLoginMethodsService"/> de «Mi cuenta».
/// </summary>
internal sealed class ProfileReadSource(IProfileService profiles, IAccountLoginMethodsService accounts, ILoginMethodReader methods,
    LoginMethodAvailabilityPolicy availability) : IReadCapabilitySource
{
    internal const string Account = "my_account";
    internal const string Organizations = "my_organizations";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Account, 1, Access.Consumer, [], null, [])
        {
            Exposure = CapabilityExposure.Person,
            Routes = ["GET api/me", "GET api/me/login-methods"],
            Screen = "personal.account",
        },
        new(Organizations, 1, Access.Consumer, [], null, [])
        {
            Exposure = CapabilityExposure.Person,
            Routes = ["GET api/me"],
            Screen = "personal.account",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        var profile = await profiles.GetAsync(cancellationToken);
        if (profile.IsFailure) return profile.Error;
        return capability.Key switch
        {
            Account => await AccountAsync(profile.Value, cancellationToken),
            Organizations => ProjectOrganizations(profile.Value.Organizations),
            _ => throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Profile capability."),
        };
    }

    private async Task<Result<CapabilityData>> AccountAsync(MeResponse me, CancellationToken ct)
    {
        var account = await accounts.ListAsync(ct);
        if (account.IsFailure) return account.Error;
        var stored = await methods.ListByUserIdAsync(me.Id, ct);
        var rows = new List<AccountLoginOverviewMethod>();
        foreach (var method in account.Value.Methods.Take(CapabilityLimits.PageRows))
        {
            var source = stored.SingleOrDefault(row => row.Id == method.Id);
            rows.Add(new AccountLoginOverviewMethod(method.Type.ToString(),
                PersonalDataMask.LoginMethod(method.Type, method.Value ?? string.Empty, method.Type == LoginMethodType.Google ? method.Value : null),
                method.IsVerified, source is not null && await availability.IsAvailableAsync(me.Id, source, ct)));
        }
        var overview = new AccountLoginOverview(me.DisplayName, rows);
        var projection = new CapabilityAssistantProjection(new
        {
            overview.DisplayName,
            LoginMethods = overview.Methods.Select(method => new
            {
                method.Type,
                MaskedValue = method.Type == nameof(LoginMethodType.Phone) ? null : method.MaskedValue,
                method.IsVerified,
                method.IsAvailable,
            }).ToArray(),
            Partial = false,
        }, Array.Empty<CapabilitySubject>());
        return CapabilityValue.Of(overview, projection);
    }

    private static CapabilityValue<IReadOnlyList<OrganizationSummary>> ProjectOrganizations(IReadOnlyList<OrganizationSummary> organizations)
    {
        var ordered = organizations.OrderBy(row => row.Name, StringComparer.Ordinal).ThenBy(row => row.Id).ToArray();
        var projection = new CapabilityAssistantProjection(new
        {
            Items = ordered.Take(CapabilityLimits.PageRows).Select(row => new
            {
                row.Id,
                row.Name,
                Status = row.Status.ToString(),
                row.RoleName,
                MemberStatus = row.MemberStatus.ToString(),
                row.IsSelectable,
            }).ToArray(),
            TotalCount = ordered.Length,
            HasNext = ordered.Length > CapabilityLimits.PageRows,
            Partial = false,
        }, Array.Empty<CapabilitySubject>());
        return CapabilityValue.Of(organizations, projection);
    }
}
