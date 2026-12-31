using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Revalida la lectura total justo antes de entregar la ficha de Sistema en «De todos».</summary>
internal sealed class HelpdeskFailureSummaryPolicy(HelpdeskAccessGuard access)
{
    internal async Task<HelpdeskFailureSummary?> ProjectAsync(HelpdeskReadAccess initial, bool all,
        HelpdeskFailureSummaryRow row, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!all || !initial.CanReadAll || initial.Member is not { CanReadAll: true }
            || initial.CredentialId is not null || initial.TenantId != row.OrganizationId
            || row.OccurredAtUtc.Kind != DateTimeKind.Utc || string.IsNullOrWhiteSpace(row.Reference)
            || row.Status is not (HelpdeskRequestStatus.Received or HelpdeskRequestStatus.InProgress or HelpdeskRequestStatus.Resolved))
            return null;

        var current = await access.CheckReadAsync(all: true, allowIntegration: false, ct);
        ct.ThrowIfCancellationRequested();
        if (current.IsFailure || !initial.SameActor(current.Value)) return null;
        return new(row.Reference, row.OccurredAtUtc, row.Status);
    }
}
