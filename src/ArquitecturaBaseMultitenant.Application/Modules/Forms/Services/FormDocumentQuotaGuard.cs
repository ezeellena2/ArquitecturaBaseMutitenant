using ArquitecturaBaseMultitenant.Application.Common.Quotas;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Admite ambas cuotas de una lectura dentro de la transacción que sella su inicio.</summary>
internal sealed class FormDocumentQuotaGuard(ITenantContext tenant, IPrivacyKeyHasher hashes, WindowQuotaWindowResolver windows,
    IWindowQuotaCounter counter, IOptions<FormsOptions> options)
{
    internal async Task<IReadOnlyList<WindowQuotaKey>?> TryReserveAsync(StructuredRecipient sender, string timeZoneId, CancellationToken ct)
    {
        var organizationId = tenant.RequiredTenantId;
        var window = windows.CurrentCivilDay(timeZoneId);
        var (kind, senderId) = sender switch
        {
            { Kind: StructuredRecipientKind.Member, UserId: { } userId } => (WindowQuotaSubjectKind.Account, userId),
            { Kind: StructuredRecipientKind.Contact, ContactId: { } contactId } => (WindowQuotaSubjectKind.Contact, contactId),
            _ => throw new ArgumentException("The reading needs a verified sender.", nameof(sender)),
        };
        var subject = new WindowQuotaKey(WindowQuotaPurpose.DocumentRead, window.Key, hashes.ForWindowQuotaSubject(organizationId, kind, senderId));
        var organization = new WindowQuotaKey(WindowQuotaPurpose.DocumentRead, window.Key,
            hashes.ForWindowQuotaSubject(organizationId, WindowQuotaSubjectKind.Organization, organizationId));
        var admitted = await counter.TryReserveAsync([
            new(subject, window.EndUtc, options.Value.DocumentReadsPerPersonPerDay),
            new(organization, window.EndUtc, options.Value.DocumentReadsPerOrganizationPerDay),
        ], 1, ct);
        return admitted.Admitted ? [subject, organization] : null;
    }

    internal Task ReleaseAsync(IReadOnlyList<WindowQuotaKey> keys, CancellationToken ct) => counter.ReleaseAsync(keys, 1, ct);

    internal async Task<DateTime?> RetryRereadAtAsync(Guid authorId, string timeZoneId, int limit, CancellationToken ct)
    {
        var window = windows.CurrentCivilDay(timeZoneId);
        var subject = hashes.ForWindowQuotaSubject(tenant.RequiredTenantId, WindowQuotaSubjectKind.Account, authorId);
        var key = new WindowQuotaKey(WindowQuotaPurpose.DocumentReread, window.Key, subject);
        var admission = await counter.TryReserveAsync([new(key, window.EndUtc, limit)], 1, ct);
        return admission.Admitted ? null : window.EndUtc;
    }
}
