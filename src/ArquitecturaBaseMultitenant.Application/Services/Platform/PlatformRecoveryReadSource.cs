using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>La lectura de las recuperaciones pendientes de Plataforma (ADR 0074), con el mismo <see cref="IPlatformRecoveryService"/> de su pantalla.</summary>
internal sealed class PlatformRecoveryReadSource(IPlatformRecoveryService recoveries) : IReadCapabilitySource
{
    internal const string Recoveries = "platform_recoveries";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Recoveries, 1, Access.Platform, [PlatformPermissions.Recoveries.Manage], null,
            [new("status", "string", true, [nameof(AccountRecoveryStatus.Pending)]), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/recoveries/paged"],
            Screen = "platform.recoveries",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Recoveries) throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Platform recoveries capability.");
        var result = await recoveries.ListAsync(new ListPlatformRecoveriesRequest
        {
            Status = AccountRecoveryStatus.Pending,
            Page = arguments.Page,
            PageSize = arguments.PageSize,
        }, cancellationToken);
        if (result.IsFailure) return result.Error;
        var page = result.Value;
        var rows = page.Items.Take(CapabilityLimits.PageRows).ToArray();
        var subjects = rows
            .Where(row => row.AccountId is { } id && id != Guid.Empty)
            .Select(row => CapabilitySubject.Account(row.AccountId!.Value, row.AccountName))
            .ToArray();
        return CapabilityValue.Of(page, new CapabilityAssistantProjection(new
        {
            Items = rows.Select(row => new
            {
                row.Id,
                row.CreatedAtUtc,
                row.AccountId,
                row.AccountName,
                PreviousMethodType = row.PreviousMethodType.ToString(),
                NewMethodType = row.NewMethodType.ToString(),
                Status = row.Status.ToString(),
                row.DecidedAtUtc,
            }).ToArray(),
            page.TotalCount,
            page.HasNext,
            Partial = false,
        }, subjects));
    }
}
