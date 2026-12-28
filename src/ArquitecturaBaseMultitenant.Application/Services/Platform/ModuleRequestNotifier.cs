using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Un correo por administrador. El plazo y la marca se leen una vez por decisión y el formato una vez por idioma.</summary>
internal sealed class ModuleRequestNotifier(IMemberNoticeReader members, IOutbox outbox, IOutboxValidityPolicy validity,
    IEmailTemplateRenderer templates, IPlatformSettingsReader settings, ModuleTexts texts, DisplayFormatter formatter,
    TimeProvider clock)
{
    internal async Task NotifyAsync(ModuleRequest request, TenantRow organization, string zone, bool wasOn, CancellationToken ct)
    {
        if (organization.Status != TenantStatus.Active || request.TenantId != organization.Id) return;
        var contacts = await members.ListNoticeContactsAsync(Permissions.Modules.Manage, ct);
        var recipients = contacts.GroupBy(row => row.UserId).Select(group => NoticeEmailPolicy.Choose(organization.Id, group))
            .OfType<MemberNoticeContactRow>().ToArray();
        if (recipients.Length == 0) return;

        var branding = await settings.FindBrandingAsync(ct);
        var deadline = await validity.ResolveDeadlineUtcAsync(OutboxValidityCategory.AccountNoticesAndAlerts,
            clock.GetUtcNow().UtcDateTime, ct);
        var options = new OutboxEnqueueOptions(DiscardAfterUtc: deadline);
        foreach (var language in recipients.GroupBy(row => row.Culture, StringComparer.OrdinalIgnoreCase))
        {
            var format = await formatter.CreateAsync(language.Key, zone, ct);
            var notice = new AccountNotice.ModuleRequestDecided(organization.Name, texts.Name(request.FeatureKey, format.Profile.Culture),
                request.State == ModuleRequestState.Approved, wasOn,
                request.ExpiresOn is { } day ? formatter.FormatDate(day, format) : null, request.PublicReason, branding);
            foreach (var recipient in language)
            {
                var email = await templates.RenderAccountNoticeAsync(recipient.Address,
                    notice with { RecipientName = recipient.Name }, format.Profile, ct);
                outbox.Enqueue(OutboxChannel.Email, JsonSerializer.Serialize(email), recipient.UserId, options);
            }
        }
    }
}
