using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>
/// El dataset <c>whatsapp_chats@1</c> (ADR 0074, pilar 2) del módulo WhatsApp: los chats de las dos bandejas de la organización,
/// uno por fila. Cruza las bandejas, así que pide los permisos de las dos. Se va con el módulo, con sus textos.
/// </summary>
internal sealed class WhatsAppChatDatasetSource(ApplicationDbContext context, ITenantContext tenantContext, IUserDisplayNameReader people)
    : ReportDatasetQuery<WhatsAppChatDatasetSource.Row>, IReportDatasetSource
{
    internal static readonly ReportDatasetDefinition Chats = new()
    {
        Key = "whatsapp_chats",
        Version = 1,
        Access = Access.Business,
        Permissions = [Permissions.WhatsApp.Customers, Permissions.WhatsApp.Internal],
        Exposure = CapabilityExposure.Organization,
        Routes =
        [
            "GET api/organization/whatsapp/customers/conversations",
            "GET api/organization/whatsapp/internal/conversations",
        ],
        Screen = "business.whatsapp.customers",
        Module = WhatsAppFeature.Key,
        SubjectDimension = "assignee",
        Dimensions =
        [
            ReportDimension.Choice("inbox", ReportDimensionType.Enum),
            ReportDimension.Choice("team", ReportDimensionType.Uuid),
            ReportDimension.Choice("assignee", ReportDimensionType.Uuid),
            ReportDimension.YesNo("awaiting_reply"),
            ReportDimension.Instant("started_at"),
            ReportDimension.Instant("last_message_at"),
        ],
        Metrics = [new ReportMetric("count", ReportMetricKind.Count)],
        Texts = WhatsAppTexts.ResourceManager,
    };

    public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } = [Chats];

    public override string DatasetId => Chats.Id;

    protected override IReadOnlyDictionary<string, LambdaExpression> Fields { get; } = new Dictionary<string, LambdaExpression>
    {
        ["inbox"] = Field(row => row.Inbox),
        ["team"] = Field(row => row.TeamId),
        ["assignee"] = Field(row => row.AssigneeUserId),
        ["awaiting_reply"] = Field(row => row.AwaitingReply),
        ["started_at"] = Field(row => row.StartedAtUtc),
        ["last_message_at"] = Field(row => row.LastMessageAtUtc),
    };

    protected override IQueryable<Row> Query()
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<WhatsAppChat>().AsNoTracking().Where(chat => chat.TenantId == tenantId).Select(chat => new Row
        {
            Inbox = chat.Inbox,
            TeamId = chat.TeamId,
            AssigneeUserId = chat.AssigneeUserId,
            AwaitingReply = chat.AwaitingReply,
            StartedAtUtc = chat.StartedAtUtc,
            LastMessageAtUtc = chat.LastMessageAtUtc,
        });
    }

    protected override async Task<IReadOnlyDictionary<Guid, string>?> NamesAsync(string dimension, IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken) => dimension switch
        {
            "team" => await context.Set<WhatsAppTeam>().AsNoTracking()
                .Where(team => team.TenantId == tenantContext.RequiredTenantId && ids.Contains(team.Id))
                .ToDictionaryAsync(team => team.Id, team => team.Name, cancellationToken),
            "assignee" => await people.FindLabelsAsync(ids, cancellationToken),
            _ => null,
        };

    /// <summary>Un chat, sin el contacto ni los mensajes.</summary>
    internal sealed class Row
    {
        public WhatsAppInbox Inbox { get; init; }
        public Guid? TeamId { get; init; }
        public Guid? AssigneeUserId { get; init; }
        public bool AwaitingReply { get; init; }
        public DateTime StartedAtUtc { get; init; }
        public DateTime LastMessageAtUtc { get; init; }
    }
}
