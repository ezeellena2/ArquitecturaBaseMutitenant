using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Consulta y modifica las reglas globales con evento en el mismo commit y caché posterior.</summary>
internal sealed class PlatformSettingsService(IPlatformSettingsReader reader, IPlatformSettingsRepository repository,
    IUnitOfWork unitOfWork, IRequestValidator validator, PlatformSettingsAuditWriter audit, IEmailBrandingDefaults branding,
    IEnumerable<IOutboxValidityObserver> validityObservers,
    TimeProvider timeProvider, ILogger<PlatformSettingsService> logger) : IPlatformSettingsService
{
    public Task<Result<PlatformSettingsResponse>> GetAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PlatformSettingsResponse>(logger, timeProvider, "GetPlatformSettings", async () =>
        {
            var settings = await reader.FindAsync(cancellationToken);
            return settings is null ? SettingsErrors.NotFound :
                new PlatformSettingsResponse(settings.ConsumerSignup, settings.BusinessSignup, settings.MaxOwnedOrganizations,
                    settings.SalesEmail, settings.SupportEmail, settings.Version,
                    PlatformRateLimitsResponse.From(settings.RateLimits ?? PlatformRateLimits.Initial),
                    settings.LoginAuditRetentionMonths, settings.LoginCodeRetentionDays, settings.ClosedInvitationRetentionDays,
                    // Sin nombre ni logo guardados, los de la configuración de arranque (273, 0060): lo que llega en los correos.
                    settings.AppName ?? branding.AppName, settings.SenderName ?? branding.SenderName,
                    PlatformSettings.EffectiveLogoUrl(settings.EmailLogoUrl, branding.LogoUrl), branding.SenderAddress)
                {
                    IntegrationFeedbackRetentionDays = settings.IntegrationFeedbackRetentionDays,
                    OutboxValidity = settings.OutboxValidity,
                };
        });

    public Task<Result<PlatformContactResponse>> GetContactAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PlatformContactResponse>(logger, timeProvider, "GetPlatformContact", async () =>
        {
            var settings = await reader.FindAsync(cancellationToken);
            return settings is null ? SettingsErrors.NotFound : new PlatformContactResponse(settings.SalesEmail, settings.SupportEmail);
        });

    public Task<Result<VersionResponse>> UpdateAsync(UpdatePlatformSettingsRequest request,
        CancellationToken cancellationToken) => UpdateCoreAsync(request, null, null, cancellationToken);

    internal Task<Result<VersionResponse>> UpdateAsync(UpdatePlatformSettingsRequest request,
        int? moduleTrialDays, int? modulePriceNoticeDays, CancellationToken cancellationToken) =>
        UpdateCoreAsync(request, moduleTrialDays, modulePriceNoticeDays, cancellationToken);

    private Task<Result<VersionResponse>> UpdateCoreAsync(UpdatePlatformSettingsRequest request,
        int? moduleTrialDays, int? modulePriceNoticeDays, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<VersionResponse>(logger, timeProvider, "UpdatePlatformSettings", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var salesEmail = EmailInput.Parse(request.SalesEmail, "salesEmail");
            if (salesEmail.IsFailure) return salesEmail.Error;
            var supportEmail = EmailInput.Parse(request.SupportEmail, "supportEmail");
            if (supportEmail.IsFailure) return supportEmail.Error;
            var result = await unitOfWork.ExecuteInTransactionAsync<Result<PlatformSettings>>(async ct =>
            {
                var settings = await repository.GetForUpdateAsync(request.Version!.Value, ct);
                if (settings is null) return SettingsErrors.NotFound;
                var changes = new SecurityEventChanges();
                if (moduleTrialDays.HasValue || modulePriceNoticeDays.HasValue)
                {
                    if (settings.Version != request.Version) return Domain.Common.RequestErrors.ConcurrencyConflict;
                    var trial = moduleTrialDays ?? settings.ModuleTrialDays;
                    var notice = modulePriceNoticeDays ?? settings.ModulePriceNoticeDays;
                    changes.AddCount("moduleTrialDays", settings.ModuleTrialDays, trial);
                    changes.AddCount("modulePriceNoticeDays", settings.ModulePriceNoticeDays, notice);
                    var terms = settings.UpdateModuleTerms(trial, notice);
                    if (terms.IsFailure) return terms.Error;
                }
                changes.AddEnum("consumerSignup", settings.ConsumerSignup, request.ConsumerSignup!.Value);
                changes.AddEnum("businessSignup", settings.BusinessSignup, request.BusinessSignup!.Value);
                changes.AddCount("maxOwnedOrganizations", settings.MaxOwnedOrganizations, request.MaxOwnedOrganizations);
                // Los correos son datos de contacto: el diff solo dice que cambiaron.
                if (settings.SalesEmail != salesEmail.Value) changes.AddBoolean("salesEmailChanged", false, true);
                if (settings.SupportEmail != supportEmail.Value) changes.AddBoolean("supportEmailChanged", false, true);
                // Sin rateLimits se conservan las cuotas; con ellas, el diff nombra cada valor que cambió.
                var rateLimits = request.RateLimits?.ToLimits(settings.RateLimits.IntegrationCall);
                if (rateLimits is not null) AddRateLimitChanges(changes, settings.RateLimits, rateLimits);
                AddRuleChanges(changes, settings, request);
                var changed = settings.Update(request.ConsumerSignup!.Value, request.BusinessSignup!.Value,
                    request.MaxOwnedOrganizations!.Value, salesEmail.Value, supportEmail.Value, rateLimits);
                if (changed.IsFailure) return changed.Error;
                changed = settings.UpdateRules(request.LoginAuditRetentionMonths, request.LoginCodeRetentionDays,
                    request.ClosedInvitationRetentionDays, request.AppName, request.SenderName, request.EmailLogoUrl,
                    request.IntegrationFeedbackRetentionDays);
                if (changed.IsFailure) return changed.Error;
                var broadcastsHours = settings.OutboxBroadcastsHours;
                changed = UpdateOutboxValidity(changes, settings, request.OutboxValidity);
                if (changed.IsFailure) return changed.Error;
                if (settings.OutboxBroadcastsHours < broadcastsHours)
                    foreach (var observer in validityObservers) await observer.OnValidityShortenedAsync(OutboxValidityCategory.Broadcasts, ct);
                repository.MarkUpdated(settings);
                audit.Record(request.Reason!, changes);
                return settings;
            }, CommitPolicy.OnSuccess, cancellationToken);
            return VersionResponse.Of(result);
        });
    }

    /// <summary>Los plazos (272) con su valor; el nombre, el remitente y el logo (273), solo que cambiaron.</summary>
    private static void AddRuleChanges(SecurityEventChanges changes, PlatformSettings settings, UpdatePlatformSettingsRequest request)
    {
        if (request.LoginAuditRetentionMonths is { } months)
            changes.AddCount("loginAuditRetentionMonths", settings.LoginAuditRetentionMonths, months);
        if (request.LoginCodeRetentionDays is { } codeDays)
            changes.AddCount("loginCodeRetentionDays", settings.LoginCodeRetentionDays, codeDays);
        if (request.ClosedInvitationRetentionDays is { } invitationDays)
            changes.AddCount("closedInvitationRetentionDays", settings.ClosedInvitationRetentionDays, invitationDays);
        if (request.IntegrationFeedbackRetentionDays is { } feedbackDays)
            changes.AddCount("integrationFeedbackRetentionDays", settings.IntegrationFeedbackRetentionDays, feedbackDays);
        if (request.AppName is not null && request.AppName.Trim() != settings.AppName) changes.AddBoolean("appNameChanged", false, true);
        if (request.SenderName is not null && request.SenderName.Trim() != settings.SenderName)
            changes.AddBoolean("senderNameChanged", false, true);
        if (request.EmailLogoUrl is not null && request.EmailLogoUrl != settings.EmailLogoUrl)
            changes.AddBoolean("emailLogoUrlChanged", false, true);
    }

    private static void AddRateLimitChanges(SecurityEventChanges changes, PlatformRateLimits before, PlatformRateLimits after)
    {
        foreach (var profile in Enum.GetValues<RateLimitProfile>())
        {
            var key = "rateLimits." + RateLimitProfiles.Name(profile);
            changes.AddCount(key + ".permitLimit", before.For(profile).PermitLimit, after.For(profile).PermitLimit);
            changes.AddCount(key + ".windowSeconds", before.For(profile).WindowSeconds, after.For(profile).WindowSeconds);
        }
    }

    private static Result UpdateOutboxValidity(SecurityEventChanges changes, PlatformSettings settings, OutboxValidityInput? input)
    {
        if (input is null) return Result.Success();
        var saved = input.ToSettings();
        changes.AddCount("outboxValidity.botAutoReplyMinutes", settings.OutboxBotAutoReplyMinutes, saved.BotAutoReplyMinutes);
        changes.AddCount("outboxValidity.chatAndTemplatesHours", settings.OutboxChatAndTemplatesHours, saved.ChatAndTemplatesHours);
        changes.AddCount("outboxValidity.broadcastsHours", settings.OutboxBroadcastsHours, saved.BroadcastsHours);
        changes.AddCount("outboxValidity.accountNoticesAndAlertsHours", settings.OutboxAccountNoticesAndAlertsHours,
            saved.AccountNoticesAndAlertsHours);
        changes.AddCount("outboxValidity.mandatoryLegalNoticesHours", settings.OutboxMandatoryLegalNoticesHours,
            saved.MandatoryLegalNoticesHours);
        return settings.UpdateOutboxValidity(saved);
    }
}
