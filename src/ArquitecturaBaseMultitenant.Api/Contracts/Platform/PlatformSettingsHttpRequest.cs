using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Platform;

/// <summary>
/// Sin <c>rateLimits</c> se conservan las cuotas guardadas; con ellas, van los doce perfiles completos (E9). Los plazos (272) y
/// el nombre, el remitente y el logo de los correos (273) que faltan conservan lo guardado.
/// </summary>
public sealed record UpdatePlatformSettingsHttpRequest(ConsumerSignupMode? ConsumerSignup, BusinessSignupMode? BusinessSignup,
    int? MaxOwnedOrganizations, string? SalesEmail, string? SupportEmail, uint? Version, string? Reason,
    PlatformRateLimitsInput? RateLimits = null, int? LoginAuditRetentionMonths = null, int? LoginCodeRetentionDays = null,
    int? ClosedInvitationRetentionDays = null, string? AppName = null, string? SenderName = null, string? EmailLogoUrl = null)
{
    public int? IntegrationFeedbackRetentionDays { get; init; }
    public int? ModuleTrialDays { get; init; }
    public int? ModulePriceNoticeDays { get; init; }
    public OutboxValidityInput? OutboxValidity { get; init; }

    public override string ToString() => nameof(UpdatePlatformSettingsHttpRequest);

    public UpdatePlatformSettingsRequest ToModel() =>
        new(ConsumerSignup, BusinessSignup, MaxOwnedOrganizations, SalesEmail, SupportEmail, Version, Reason, RateLimits)
        {
            LoginAuditRetentionMonths = LoginAuditRetentionMonths,
            LoginCodeRetentionDays = LoginCodeRetentionDays,
            ClosedInvitationRetentionDays = ClosedInvitationRetentionDays,
            IntegrationFeedbackRetentionDays = IntegrationFeedbackRetentionDays,
            ModuleTrialDays = ModuleTrialDays,
            ModulePriceNoticeDays = ModulePriceNoticeDays,
            OutboxValidity = OutboxValidity,
            AppName = AppName,
            SenderName = SenderName,
            EmailLogoUrl = EmailLogoUrl,
        };
}
