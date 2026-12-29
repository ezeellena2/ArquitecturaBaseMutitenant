using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Users;

using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Advierte en la campana sobre las credenciales de integración próximas a vencer.</summary>
internal sealed class IntegrationCredentialExpiryNotificationSource(IFeatureService features,
    IIntegrationCredentialExpiryRepository expiries, TimeProvider timeProvider) : INotificationSource
{
    public string Area => "integrationCredentialExpiring";
    public System.Resources.ResourceManager Texts => IntegrationsTexts.ResourceManager;

    public const string Kind = "integrationCredentialExpiring";

    public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Access != Access.Business || !context.Can(Permissions.Integrations.Manage)
            || !await features.IsEnabledAsync(IntegrationsFeature.Key, cancellationToken)) return [];
        context.ConfirmAccess();
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var rows = await expiries.ListWindowAsync(nowUtc, nowUtc.AddDays(IntegrationCredential.ExpiryNoticeDays),
            NotificationListResponse.Limit, cancellationToken);
        return [.. rows.Select(ToNotice)];
    }

    private static NotificationItem ToNotice(IntegrationCredentialExpiryRow row) => new(
        string.Create(CultureInfo.InvariantCulture, $"{Kind}:{row.CredentialId:N}:{row.ExpiresAtUtc.Ticks}"), Kind,
        new Dictionary<string, string>
        {
            ["name"] = row.Name,
            ["expiresAtUtc"] = VersionWireFormatter.FormatUtcInstant(row.ExpiresAtUtc),
        },
        row.ExpiresAtUtc.AddDays(-IntegrationCredential.ExpiryNoticeDays),
        ReturnUrls.CredentialDetail(row.CredentialId), Read: false);
}
