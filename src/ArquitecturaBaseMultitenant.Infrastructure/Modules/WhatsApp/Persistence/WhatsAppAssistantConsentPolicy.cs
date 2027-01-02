using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Releer en la organización evita decidir con los permisos del espacio Personal. El bloqueo de la cuenta lo tiene el escritor.</summary>
internal sealed class WhatsAppAssistantConsentPolicy(WhatsAppAssistantOrganizationScope organizations,
    IEnumerable<IEmployeeAssistantConsent> current) : IWhatsAppAssistantConsentPolicy
{
    public string? NoticeVersion => current.SingleOrDefault()?.NoticeVersion;

    public Task AcceptNoticeAsync(Guid userId, Access access, string noticeVersion, CancellationToken ct) =>
        current.Single().AcceptNoticeAsync(userId, access, noticeVersion, ct);

    public Task<bool> IsOfferedAsync(Guid organizationId, Guid userId, CancellationToken ct) =>
        organizations.ReadAsync(organizationId, services => IsOfferedAsync(services, organizationId, userId, ct));

    public Task<Result> CheckAsync(Guid organizationId, Guid userId, Guid periodId, Guid phoneId, string noticeVersion,
        CancellationToken ct) => organizations.ReadAsync<Result>(organizationId, async services =>
        {
            if (!await IsOfferedAsync(services, organizationId, userId, ct)) return AccessErrors.Wrong;
            var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(userId, ct);
            if (member is not { Status: MemberStatus.Active, UserStatus: UserStatus.Active, PeriodId: { } period } || period != periodId)
                return AccessErrors.NotMember;
            var verified = await services.GetRequiredService<ApplicationDbContext>().LoginMethods.AsNoTracking().AnyAsync(
                method => method.Id == phoneId && method.UserId == userId && method.Type == LoginMethodType.Phone
                    && method.VerifiedAtUtc != null, ct);
            return verified ? await Consent(services)!.CheckAsync(userId, noticeVersion, ct) : AccessErrors.Wrong;
        });

    private static async Task<bool> IsOfferedAsync(IServiceProvider services, Guid organizationId, Guid userId, CancellationToken ct) =>
        Consent(services) is { } consent
        && await services.GetRequiredService<ITenantReader>().FindByIdAsync(organizationId, ct) is
        { Kind: TenantKind.Business, Status: TenantStatus.Active }
        && await services.GetRequiredService<IPlatformTenantFeatureAvailability>()
            .IsBusinessModuleEnabledAsync(organizationId, WhatsAppFeature.Key, ct)
        && await consent.IsOfferedAsync(userId, ct);

    // Sin el módulo Asistente no hay nada que permitir.
    private static IEmployeeAssistantConsent? Consent(IServiceProvider services) =>
        services.GetServices<IEmployeeAssistantConsent>().SingleOrDefault();
}
