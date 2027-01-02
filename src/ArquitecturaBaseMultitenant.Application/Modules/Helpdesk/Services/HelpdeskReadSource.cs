using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Consultas de Soporte de la organización. Una credencial técnica nunca accede a «Míos» ni al enlace personal.</summary>
internal sealed class HelpdeskReadSource(IHelpdeskRequestQueryService queries, IHelpdeskRequestService requests,
    HelpdeskReplyBuilder replies, IExecutionActorContext actors) : IReadCapabilitySource
{
    private const int ShortPageSize = 5;
    internal const string Own = "my_helpdesk_requests";
    internal const string Detail = "my_helpdesk_request";
    internal const string All = "org_helpdesk_requests";
    internal const string Limits = "org_helpdesk_limits";
    private static readonly CapabilityExposure Summary = CapabilityExposure.Person.Without(CapabilityChannel.WhatsApp,
        "El resumen por identificador también admite pedidos ajenos con lectura general. Internos usa las listas.");

    private static readonly CapabilityParameter[] Filters =
    [
        new("cursor", "string"),
        new("search", "string"),
        new("type", "string", Values: Enum.GetNames<HelpdeskRequestType>()),
        new("status", "string", Values: ["Open", .. Enum.GetNames<HelpdeskRequestStatus>()]),
        new("fromUtc", "utc"),
        new("toUtc", "utc"),
    ];

    public ResourceManager Texts => HelpdeskTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Own, 1, Access.Business, [Permissions.Helpdesk.Request], HelpdeskFeature.Key,
            [.. Filters, new("onlyUnseen", "boolean")])
        {
            Exposure = CapabilityExposure.Person,
            ExternalText = ["items[].title", "items[].number"],
            Routes = ["GET api/organization/helpdesk/own-requests"],
            Screen = "business.helpdesk",
        },
        new(Detail, 1, Access.Business, [Permissions.Helpdesk.Request], HelpdeskFeature.Key, [new("id", "uuid", true)])
        {
            Exposure = Summary,
            ExternalText = ["title", "number"],
            Routes = ["GET api/organization/helpdesk/requests/{id}"],
            Screen = "business.helpdesk.detail",
        },
        HelpdeskReplyBuilder.Read,
        HelpdeskReplyBuilder.OrganizationRead,
        new(All, 1, Access.Business, [Permissions.Helpdesk.ReadAll], HelpdeskFeature.Key, [.. Filters, new("requestedByUserId", "uuid")])
        {
            Exposure = CapabilityExposure.Organization,
            ExternalText = ["items[].title", "items[].number", "items[].requestedBy"],
            Routes = ["GET api/organization/helpdesk/requests"],
            Screen = "business.helpdesk",
        },
        new(Limits, 1, Access.Business, [Permissions.Helpdesk.Request], HelpdeskFeature.Key, [])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/helpdesk/limits"],
            Screen = HelpdeskScreenSource.CreateKey,
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        switch (capability.Key)
        {
            case Own:
            case All:
                return await PageAsync(capability, arguments, cancellationToken);
            case HelpdeskReplyBuilder.Personal:
                return await replies.BuildAsync(arguments, cancellationToken);
            case HelpdeskReplyBuilder.Technical:
                return await replies.ForOrganizationAsync(arguments, cancellationToken);
            case Detail:
                var summary = await queries.GetSummaryAsync(arguments.Id("id")!.Value, cancellationToken);
                if (summary.IsFailure) return summary.Error;
                var item = HelpdeskReadItem.From(summary.Value);
                return CapabilityValue.Of(item, new(item, [])
                {
                    Recheck = CapabilityReadCheck.For<HelpdeskReadSource>(capability, arguments,
                        data => data is CapabilityValue<HelpdeskReadItem> current && current.Value == item),
                });
            case Limits:
                var limits = await requests.GetLimitsAsync(cancellationToken);
                if (limits.IsFailure) return limits.Error;
                var value = limits.Value;
                return CapabilityValue.Of(value, new(value, [])
                {
                    Recheck = CapabilityReadCheck.For<HelpdeskReadSource>(capability, arguments,
                        data => data is CapabilityValue<HelpdeskLimitsResponse> current && current.Value == value),
                });
            default:
                throw Invariant.Broken("Unknown helpdesk read.");
        }
    }

    private async Task<Result<CapabilityData>> PageAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
    {
        var own = capability.Key == Own;
        var phone = actors.Actor?.Channel == CapabilityChannel.WhatsApp;
        // «De todos» mezcla pedidos de varias personas: por WhatsApp ningún privado muestra su título, tampoco el propio.
        var hide = phone && !own;
        var privateTitle = HelpdeskTexts.Get("Request.PrivateTitle", CultureInfo.CurrentUICulture);
        var query = new HelpdeskRequestsQuery(arguments.Text("search"), arguments.EnumValue<HelpdeskRequestType>("type"),
            arguments.Text("status"), arguments.Instant("fromUtc"), arguments.Instant("toUtc"), arguments.Text("cursor"),
            own || phone ? ShortPageSize : CapabilityLimits.PageRows, arguments.Id("requestedByUserId"), arguments.Flag("onlyUnseen") == true);
        var result = await queries.ListForChannelAsync(query, own, ct);
        if (result.IsFailure) return result.Error;
        var (page, authors, closedDays, inactiveDays, incomplete) = result.Value;
        var items = page.Items.Select(item => HelpdeskReadItem.From(hide && item.IsPrivate ? item with { Title = privateTitle } : item));
        var visible = new HelpdeskReadPage([.. items], page.NextCursor,
            page.HasMore, page.TotalCount, page.TotalCapped, closedDays, inactiveDays, incomplete,
            page.HasMore || query.After is not null || page.TotalCapped);
        CapabilitySubject[] subjects = authors is null ? [] :
            [.. authors.OrderBy(author => author.Key).Select(author => CapabilitySubject.Account(author.Key, author.Value))];
        return CapabilityValue.Of(visible, new(visible, subjects)
        {
            Recheck = CapabilityReadCheck.For<HelpdeskReadSource>(capability, arguments,
                data => data is CapabilityValue<HelpdeskReadPage> current && visible.SameContent(current.Value)
                    && current.AssistantProjection is { } projection && subjects.SequenceEqual(projection.Subjects)),
        });
    }
}
