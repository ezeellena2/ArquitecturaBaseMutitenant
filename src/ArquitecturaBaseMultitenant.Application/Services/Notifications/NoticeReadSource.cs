using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>Consulta la campana del acceso actual. El modelo no recibe enlaces, parámetros ni identificadores.</summary>
internal sealed class NoticeReadSource(INotificationService notices) : IReadCapabilitySource
{
    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new("my_notices", 1, null, [], null, [])
        {
            Exposure = CapabilityExposure.Person,
            Routes = ["GET api/notifications"],
            Screen = CapabilityScreen.PerAccess("business.notices", "personal.notices", "platform.notices"),
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments,
        CancellationToken cancellationToken)
    {
        var list = await notices.ListAsync(cancellationToken);
        if (list.IsFailure) return list.Error;
        var bell = list.Value;
        var rows = bell.Items.Take(CapabilityLimits.PageRows)
            .Select(item => new { item.Text, item.OccurredAtUtc, item.Read, item.Group }).ToArray();
        // El total incluye también las filas fuera del recorte del modelo. Solo se retiene en memoria lo que se compara.
        var visible = bell.Items.Select(Identity).ToArray();
        var missing = bell.Missing;
        return CapabilityValue.Of(bell, new(new
        {
            Items = rows,
            TotalCount = bell.Items.Count,
            bell.Unread,
            bell.Missing,
            HasNext = bell.Items.Count > rows.Length,
            Partial = bell.Missing.Count != 0,
        }, [])
        {
            Recheck = CapabilityReadCheck.For<NoticeReadSource>(capability, arguments,
                data => data is CapabilityValue<NotificationListResponse> current
                && visible.SequenceEqual(current.Value.Items.Select(Identity))
                && missing.SequenceEqual(current.Value.Missing, StringComparer.Ordinal)),
        });

        static (string, string, DateTime, bool, string) Identity(NotificationItem item) =>
            (item.Id, item.Text, item.OccurredAtUtc, item.Read, item.Group);
    }
}
