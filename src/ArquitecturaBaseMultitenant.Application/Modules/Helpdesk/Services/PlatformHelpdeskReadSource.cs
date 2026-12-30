using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Consultas del operador sobre la bandeja central. Releer una fila no abre el detalle en la organización.</summary>
internal sealed class PlatformHelpdeskReadSource(IPlatformHelpdeskService inbox) : IReadCapabilitySource
{
    internal const string Requests = "platform_helpdesk_requests";
    internal const string Summary = "platform_helpdesk_summary";

    private static readonly CapabilityParameter[] Filters =
    [
        new("organizationId", "uuid"), new("fromUtc", "utc"), new("toUtc", "utc"), new("cursor", "string"),
    ];

    public ResourceManager Texts => HelpdeskTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Requests, 1, Access.Platform, [PlatformPermissions.Helpdesk.Read], null,
            [.. Filters, new("requestId", "uuid"), new("search", "string"),
             new("type", "string", Values: Enum.GetNames<HelpdeskRequestType>()),
             new("status", "string", Values: ["Open", .. Enum.GetNames<HelpdeskRequestStatus>()]),
             new("deliveryState", "string", Values: Enum.GetNames<HelpdeskDeliveryState>())])
        {
            Exposure = CapabilityExposure.Platform,
            Routes = ["GET api/platform/helpdesk/requests"],
            Screen = "platform.helpdesk",
            ExternalText = ["items[].title", "items[].organizationName", "items[].number"],
        },
        new(Summary, 1, Access.Platform, [PlatformPermissions.Helpdesk.Read], null, Filters)
        {
            Exposure = CapabilityExposure.PlatformWithoutPeople
                .Without(CapabilityChannel.WhatsApp, "El operador requiere la vinculación de Plataforma de E5.")
                .Without(CapabilityChannel.Mcp, "El operador requiere E5 y la autorización personal de P5."),
            Routes = ["GET api/platform/helpdesk/requests"],
            Screen = "platform.helpdesk",
            ExternalText = ["organizationsInPage[].organizationName"],
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key is not (Requests or Summary))
            throw Invariant.Broken("Unknown helpdesk read.");

        var query = new PlatformHelpdeskQuery(arguments.Text("search"), arguments.EnumValue<HelpdeskRequestType>("type"),
            arguments.Text("status"), arguments.Instant("fromUtc"), arguments.Instant("toUtc"), arguments.Text("cursor"),
            CapabilityLimits.PageRows, arguments.Id("organizationId"), arguments.EnumValue<HelpdeskDeliveryState>("deliveryState"), null)
        {
            RequestId = arguments.Id("requestId"),
            HidePrivateTitles = true,
        };
        var result = await inbox.ListAsync(query, cancellationToken);
        if (result.IsFailure) return result.Error;

        var page = result.Value;
        var requests = page.Requests;
        var rows = requests.Items.Take(CapabilityLimits.PageRows).ToArray();
        if (query.RequestId is { } id && (rows.Length != 1 || rows[0].Id != id))
            return HelpdeskRequestErrors.NotFound;
        var partial = requests.HasMore || query.Filters.After is not null || requests.TotalCapped;
        if (capability.Key == Summary) return Summarize(capability, arguments, page, rows, partial);

        var data = new
        {
            Items = rows.Select(row => new
            {
                row.Id,
                row.OrganizationId,
                row.OrganizationName,
                row.Number,
                Title = row.IsPrivate ? HelpdeskTexts.Get("Request.PrivateTitle", CultureInfo.CurrentUICulture) : row.Title,
                Type = row.Type.ToString(),
                Status = row.Status.ToString(),
                row.StatusChangedAtUtc,
                row.ReceivedAtUtc,
                DeliveryState = row.DeliveryState.ToString(),
                Url = ReturnUrls.PlatformRequest(row.Id),
            }).ToArray(),
            requests.TotalCount,
            requests.TotalCapped,
            requests.HasMore,
            requests.NextCursor,
            Partial = partial,
        };
        return Checked(capability, arguments, data, next =>
            next.Items.SequenceEqual(data.Items) && (next with { Items = data.Items }).Equals(data));
    }

    private static Result<CapabilityData> Summarize(ReadCapability capability, CapabilityArguments arguments,
        PlatformHelpdeskPageResponse page, IReadOnlyList<PlatformHelpdeskRequestResponse> rows, bool partial)
    {
        var requests = page.Requests;
        // Los contadores corresponden al filtro entero. El desglose es de esta tanda y continúa por cursor.
        var summary = new
        {
            requests.TotalCount,
            requests.TotalCapped,
            page.OpenCount,
            page.OpenCapped,
            page.PendingDeliveryCount,
            page.PendingDeliveryCapped,
            OrganizationsInPage = rows.GroupBy(row => new { row.OrganizationId, row.OrganizationName })
                .Select(group => new { group.Key.OrganizationId, group.Key.OrganizationName, Count = group.Count() })
                .ToArray(),
            requests.HasMore,
            requests.NextCursor,
            Partial = partial,
        };
        return Checked(capability, arguments, summary, next =>
            next.OrganizationsInPage.SequenceEqual(summary.OrganizationsInPage)
            && (next with { OrganizationsInPage = summary.OrganizationsInPage }).Equals(summary));
    }

    private static CapabilityValue<T> Checked<T>(ReadCapability capability, CapabilityArguments arguments,
        T data, Func<T, bool> matches) where T : class =>
        CapabilityValue.Of(data, new(data, [])
        {
            Recheck = CapabilityReadCheck.For<PlatformHelpdeskReadSource>(capability, arguments,
                current => current is CapabilityValue<T> value && matches(value.Value)),
        });
}
