using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Las lecturas de las cuentas de Plataforma (ADR 0074): la lista y la ficha de una cuenta, con el mismo
/// <see cref="IPlatformAccountService"/> de sus pantallas. Nunca exponen teléfonos en la proyección.
/// </summary>
internal sealed class PlatformAccountReadSource(IPlatformAccountService accounts) : IReadCapabilitySource
{
    internal const string Accounts = "platform_accounts";
    internal const string Account = "platform_account";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Accounts, 1, Access.Platform, [PlatformPermissions.Accounts.Read], null,
            [new("status", "string", Values: Enum.GetNames<PlatformAccountState>()), new("search", "string"), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/accounts/paged"],
            Screen = "platform.accounts",
        },
        new(Account, 1, Access.Platform, [PlatformPermissions.Accounts.Read], null,
            [new("accountId", "uuid", true)])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/accounts/{id}"],
            Screen = "platform.accounts.detail",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        return capability.Key switch
        {
            Accounts => await ListAsync(arguments, cancellationToken),
            Account => await FindAsync(arguments.Id("accountId")!.Value, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Platform accounts capability."),
        };
    }

    private async Task<Result<CapabilityData>> ListAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var result = await accounts.ListAsync(new ListPlatformAccountsRequest
        {
            State = arguments.EnumValue<PlatformAccountState>("status"),
            Search = arguments.Text("search"),
            Page = arguments.Page,
            PageSize = arguments.PageSize,
        }, ct);
        if (result.IsFailure) return result.Error;
        var page = result.Value;
        var rows = page.Items.Take(CapabilityLimits.PageRows).ToArray();
        var subjects = rows
            .Where(row => row.Id != Guid.Empty && !row.DeletionStarted)
            .Select(row => CapabilitySubject.Account(row.Id, row.DisplayName, row.PrimaryEmail?.DisplayValue))
            .ToArray();
        return CapabilityValue.Of(page, new CapabilityAssistantProjection(new
        {
            Items = rows.Select(row => new
            {
                row.Id,
                DisplayName = row.DeletionStarted ? FormattingTexts.DeletedAccount : row.DisplayName,
                PrimaryEmail = row.DeletionStarted ? null : row.PrimaryEmail?.DisplayValue,
                Kind = row.Kind.ToString(),
                State = row.State.ToString(),
                row.HasPersonalSpace,
                row.OrganizationCount,
                row.LastSignInAtUtc,
                row.InvitationExpiresAtUtc,
            }).ToArray(),
            page.TotalCount,
            page.HasNext,
            Partial = false,
        }, subjects));
    }

    private async Task<Result<CapabilityData>> FindAsync(Guid accountId, CancellationToken ct)
    {
        var result = await accounts.FindAsync(accountId, ct);
        if (result.IsFailure) return result.Error;
        var detail = result.Value;
        CapabilitySubject[] subjects = detail.Id != Guid.Empty && !detail.DeletionStarted
            ? [CapabilitySubject.Account(detail.Id, detail.DisplayName, detail.PrimaryEmail?.DisplayValue)]
            : [];
        return CapabilityValue.Of(detail, new CapabilityAssistantProjection(new
        {
            detail.Id,
            DisplayName = detail.DeletionStarted ? FormattingTexts.DeletedAccount : detail.DisplayName,
            PrimaryEmail = detail.DeletionStarted ? null : detail.PrimaryEmail?.DisplayValue,
            Kind = detail.Kind.ToString(),
            State = detail.State.ToString(),
            detail.CreatedAtUtc,
            detail.DeletedAtUtc,
            detail.LastSignInAtUtc,
            detail.InvitationExpiresAtUtc,
            detail.HasPersonalSpace,
            detail.Deletion,
            Organizations = detail.Organizations.Select(org => new
            {
                org.TenantId,
                org.Name,
                org.RoleName,
                Status = org.Status.ToString(),
                TenantStatus = org.TenantStatus.ToString(),
            }).ToArray(),
            detail.SoleOwnerOrganizations,
            detail.OperatorPermissions,
            detail.LastStateChange,
            Partial = false,
        }, subjects));
    }
}
