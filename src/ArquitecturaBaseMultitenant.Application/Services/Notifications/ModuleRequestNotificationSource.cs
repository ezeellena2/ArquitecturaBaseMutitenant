using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>Pedidos pendientes de módulos instalados para quienes pueden resolverlos. La misma fila conserva el ID al reabrirse.</summary>
internal sealed class ModuleRequestNotificationSource(IPlatformModuleRequestReader requests, IFeatureCatalog catalog,
    ModuleTexts texts) : INotificationSource
{
    public string Area => "moduleRequested";

    public const string Kind = "moduleRequested";

    public async Task<IReadOnlyList<NotificationItem>> ListAsync(NotificationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Access != Access.Platform || !context.Can(PlatformPermissions.Modules.Manage)) return [];
        context.ConfirmAccess();
        var keys = catalog.All.Where(module => module.Supports(TenantKind.Business)).Select(module => module.Key).ToArray();
        if (keys.Length == 0) return [];
        var page = await requests.ListAsync(new ListModuleRequestsRequest
        {
            Status = ModuleRequestState.Pending,
            PageSize = NotificationListResponse.Limit,
            Sort = "-requestedAtUtc",
        }, keys, cancellationToken);
        return [.. page.Items.Select(row => new NotificationItem($"{Kind}:{row.Id:N}", Kind,
            new Dictionary<string, string>
            {
                ["organization"] = row.OrganizationName,
                ["slug"] = row.OrganizationSlug ?? string.Empty,
                ["module"] = texts.Name(row.Key, CultureInfo.CurrentUICulture),
            }, row.RequestedAtUtc, $"{ReturnUrls.PlatformModuleRequestsPath}?status={ModuleRequestState.Pending}", Read: false))];
    }
}
