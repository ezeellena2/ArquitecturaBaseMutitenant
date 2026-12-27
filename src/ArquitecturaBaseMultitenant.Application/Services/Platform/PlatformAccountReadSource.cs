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

/// <summary>La lectura de las cuentas de Plataforma (ADR 0074), con el mismo <see cref="IPlatformAccountService"/> de su pantalla.</summary>
internal sealed class PlatformAccountReadSource(IPlatformAccountService accounts) : IReadCapabilitySource
{
    internal const string Accounts = "platform_accounts";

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
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Accounts) throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Platform accounts capability.");
        var result = await accounts.ListAsync(new ListPlatformAccountsRequest
        {
            State = arguments.EnumValue<PlatformAccountState>("status"),
            Search = arguments.Text("search"),
            Page = arguments.Page,
            PageSize = arguments.PageSize,
        }, cancellationToken);
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value);
    }
}
