using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormNoticeDeliveryGuard(IFormRecordRepository records, FormPdfPrivacyGuard privacy, FormActionModuleGuard module,
    FormActionRoleGuard roles)
    : IStructuredNoticeDeliveryGuard
{
    public async Task<bool> CanDeliverToRoleMemberAsync(Guid roleId, Guid userId, CancellationToken ct) =>
        await roles.RecipientFailureAsync(userId, roleId, ct) is null;

    public async Task<bool> CanDeliverLocationAsync(Guid recordId, Guid? locationAccountId, CancellationToken ct) =>
        await module.IsEnabledAsync(ct)
        && await records.FindAsync(recordId, ct) is { SupersededAtUtc: null, VoidedAtUtc: null } record
        && record.LocationAccountId == locationAccountId
        && await privacy.AllowsAsync(locationAccountId, ct);

    public async Task<bool> IsRecordCurrentAsync(Guid recordId, CancellationToken ct) =>
        await records.FindAsync(recordId, ct) is { SupersededAtUtc: null, VoidedAtUtc: null };
}
