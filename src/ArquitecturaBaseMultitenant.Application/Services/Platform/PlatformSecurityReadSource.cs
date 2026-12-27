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

/// <summary>La lectura de la auditoría de seguridad de Plataforma (ADR 0074), con el mismo <see cref="IPlatformAuditService"/> de su pantalla.</summary>
internal sealed class PlatformSecurityReadSource(IPlatformAuditService audit) : IReadCapabilitySource
{
    internal const string Security = "platform_security";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Security, 1, Access.Platform, [PlatformPermissions.Audit.Read], null, [new("cursor", "string"), new("fromUtc", "utc"), new("toUtc", "utc")])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/audit"],
            Screen = "platform.audit",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Security) throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Platform security capability.");
        var result = await audit.ListAsync(new ListPlatformAuditRequest
        {
            After = arguments.Text("cursor"),
            Limit = CapabilityLimits.PageRows,
            Period = "all",
            FromUtc = arguments.Instant("fromUtc"),
            ToUtc = arguments.Instant("toUtc"),
        }, cancellationToken);
        if (result.IsFailure) return result.Error;
        var page = result.Value;
        var rows = page.Items.Take(CapabilityLimits.PageRows).ToArray();
        var subjects = new List<CapabilitySubject>();
        foreach (var row in rows)
        {
            if (row.AuditActorId is { } actorId && actorId != Guid.Empty && !row.ActorDeletionStarted)
                subjects.Add(CapabilitySubject.Account(actorId, row.Actor));
            if (row.TargetAccountId is { } targetId && targetId != Guid.Empty && !row.TargetDeletionStarted)
                subjects.Add(CapabilitySubject.Account(targetId, row.Target));
        }
        return CapabilityValue.Of(page, new CapabilityAssistantProjection(new
        {
            Items = rows.Select(row => new
            {
                row.Id,
                row.OccurredAtUtc,
                row.Type,
                row.Action,
                row.Summary,
                // Con una organización, «sobre qué» la nombra a ella y no a la cuenta.
                Target = row is { TargetAccountId: not null, TargetTenantId: null, TargetDeletionStarted: true } ? FormattingTexts.DeletedAccount : row.Target,
                Actor = row is { AuditActorId: not null, ActorDeletionStarted: true } ? FormattingTexts.DeletedAccount : row.Actor,
                row.ActorRole,
            }).ToArray(),
            page.NextCursor,
            page.HasMore,
            Partial = false,
        }, subjects));
    }
}
