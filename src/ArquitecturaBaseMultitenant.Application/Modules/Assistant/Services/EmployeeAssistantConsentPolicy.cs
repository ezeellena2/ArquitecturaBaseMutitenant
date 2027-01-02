using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.Legal;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Comprueba por cuenta, sin usar el acceso de la sesión, la habilitación de la organización, el permiso del Asistente y la
/// versión del aviso. Solo habilita a permitir el canal. Cada pregunta y entrega vuelve a autorizar con <see cref="EmployeeAssistantAccessPolicy"/>.
/// </summary>
internal sealed class EmployeeAssistantConsentPolicy(ITenantContext tenant, IPlatformTenantFeatureAvailability features,
    IAssistantSettingsReader settings, IPermissionService permissions, IAssistantNoticeReader notices, IAssistantNoticeRepository acceptances, ILegalReader legal,
    IOptions<AssistantOptions> options, TimeProvider clock) : IEmployeeAssistantConsent
{
    public string NoticeVersion => notices.CurrentVersion;

    public async Task<bool> IsEnabledAsync(CancellationToken ct) =>
        options.Value.Channel.PersonQuestionsEnabled
        && tenant.TenantKind != TenantKind.Personal && tenant.TenantId is { } organization
        && await features.IsBusinessModuleEnabledAsync(organization, AssistantFeature.Key, ct)
        && await settings.FindOrganizationAsync(ct) is { EmployeeWhatsAppEnabled: true };

    public async Task<bool> IsOfferedAsync(Guid userId, CancellationToken ct) =>
        userId != Guid.Empty && tenant.TenantKind == TenantKind.Business && await IsEnabledAsync(ct)
        && await permissions.HasPermissionAsync(userId, Permissions.Assistant.Use, ct);

    public async Task<Result> CheckAsync(Guid userId, string noticeVersion, CancellationToken ct)
    {
        if (!await IsOfferedAsync(userId, ct)) return AccessErrors.Wrong;
        if ((await legal.ListPendingAsync(userId, clock.GetUtcNow().UtcDateTime, ct)).Count != 0) return LegalErrors.AcceptanceRequired;
        return string.Equals(noticeVersion, notices.CurrentVersion, StringComparison.Ordinal)
            ? Result.Success() : AssistantErrors.NoticeAcceptanceRequired;
    }

    public async Task AcceptNoticeAsync(Guid userId, Access access, string noticeVersion, CancellationToken ct)
    {
        await acceptances.LockAsync(userId, ct);
        if (!await notices.ExistsAsync(userId, noticeVersion, ct))
            acceptances.Add(AssistantNoticeAcceptance.Create(userId, access, noticeVersion, clock.GetUtcNow().UtcDateTime));
    }
}
