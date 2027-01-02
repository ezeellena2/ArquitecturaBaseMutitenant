using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>Consulta la campana del acceso actual y el historial de Empresa. El modelo no recibe enlaces, parámetros ni identificadores.</summary>
internal sealed class NoticeReadSource(INotificationService notices, INoticeHistoryService history) : IReadCapabilitySource
{
    internal const string History = "my_notice_history";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new("my_notices", 1, null, [], null, [])
        {
            Exposure = CapabilityExposure.Person,
            Routes = ["GET api/notifications"],
            Screen = CapabilityScreen.PerAccess("business.notices", "personal.notices", "platform.notices"),
        },
        new(History, 1, Access.Business, [], null,
        [
            new("cursor", "string"),
            new("fromUtc", "utc"),
            new("toUtc", "utc"),
            new("state", "string", Values: Enum.GetNames<NoticeEntryState>()),
            new("kind", "string"),
            new("search", "string"),
        ])
        {
            Exposure = CapabilityExposure.Person,
            Routes = ["GET api/notifications/entries", "GET api/notifications/entries/{id}"],
            Screen = "business.notices",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        if (capability.Key == History) return await HistoryAsync(capability, arguments, cancellationToken);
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

    // Preguntar no marca leído. El plazo va siempre: explica por qué algo viejo ya no está.
    private async Task<Result<CapabilityData>> HistoryAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
    {
        var listed = await history.ListAsync(new ListNoticeEntriesRequest
        {
            After = arguments.Text("cursor"),
            Limit = CapabilityLimits.PageRows,
            FromUtc = arguments.Instant("fromUtc"),
            ToUtc = arguments.Instant("toUtc"),
            State = arguments.EnumValue<NoticeEntryState>("state"),
            Kind = arguments.Text("kind"),
            Search = arguments.Text("search"),
        }, ct);
        if (listed.IsFailure) return listed.Error;
        var page = listed.Value;
        return CapabilityValue.Of(page, new(new
        {
            Items = page.Items.Select(entry => new
            {
                entry.Text,
                entry.Label,
                entry.Subject,
                entry.OccurredAtUtc,
                entry.Read,
                entry.Saved,
                entry.ExpiresAtUtc,
            }).ToArray(),
            page.NextCursor,
            page.HasMore,
            page.Missing,
            page.RetentionDays,
            page.ModuleOff,
            Partial = page.Missing.Count != 0,
        }, [])
        {
            Recheck = CapabilityReadCheck.For<NoticeReadSource>(capability, arguments,
                data => data is CapabilityValue<NoticeEntryListResponse> current
                && current.Value.Items.SequenceEqual(page.Items) && current.Value.ModuleOff == page.ModuleOff
                && current.Value.Missing.SequenceEqual(page.Missing, StringComparer.Ordinal)),
        });
    }
}
