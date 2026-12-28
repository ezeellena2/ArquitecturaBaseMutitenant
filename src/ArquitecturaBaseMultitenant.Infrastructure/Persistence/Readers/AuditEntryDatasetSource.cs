using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>
/// El dataset <c>audit_entries@1</c> (ADR 0074, pilar 2): las entradas de auditoría de la organización, una fila por entrada.
/// «Quién» es solo una persona de la organización, como en la pantalla: el operador de Plataforma y el sistema quedan vacíos y se
/// distinguen por el tipo de actor.
/// </summary>
internal sealed class AuditEntryDatasetSource(ApplicationDbContext context, ITenantContext tenantContext, IUserDisplayNameReader people)
    : ReportDatasetQuery<AuditEntryDatasetSource.Row>, IReportDatasetSource
{
    internal static readonly ReportDatasetDefinition AuditEntries = new()
    {
        Key = "audit_entries",
        Version = 1,
        Access = Access.Business,
        Permissions = [Permissions.Audit.Read],
        Exposure = CapabilityExposure.Organization,
        Routes = ["GET api/organization/audit"],
        Screen = "business.audit",
        SubjectDimension = "actor",
        Dimensions =
        [
            ReportDimension.Choice("action", ReportDimensionType.Enum),
            ReportDimension.Choice("entity_type", ReportDimensionType.Text),
            ReportDimension.Choice("actor", ReportDimensionType.Uuid),
            ReportDimension.Choice("actor_kind", ReportDimensionType.Enum),
            ReportDimension.Instant("occurred_at"),
        ],
        Metrics = [new ReportMetric("count", ReportMetricKind.Count), new ReportMetric("actors", ReportMetricKind.CountDistinct, Of: "actor")],
    };

    public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } = [AuditEntries];

    public override string DatasetId => AuditEntries.Id;

    protected override IReadOnlyDictionary<string, LambdaExpression> Fields { get; } = new Dictionary<string, LambdaExpression>
    {
        ["action"] = Field(row => row.Action),
        ["entity_type"] = Field(row => row.EntityType),
        ["actor"] = Field(row => row.ActorUserId),
        ["actor_kind"] = Field(row => row.ActorKind),
        ["occurred_at"] = Field(row => row.OccurredAtUtc),
    };

    protected override IQueryable<Row> Query()
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<AuditEntry>().AsNoTracking().Where(entry => entry.TenantId == tenantId).Select(entry => new Row
        {
            Action = entry.Action,
            EntityType = entry.EntityType,
            ActorUserId = entry.ActorKind == AuditActorKind.User ? entry.ActorId : null,
            ActorKind = entry.ActorKind,
            OccurredAtUtc = entry.OccurredAtUtc,
        });
    }

    protected override async Task<IReadOnlyDictionary<Guid, string>?> NamesAsync(string dimension, IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken) => dimension == "actor" ? await people.FindLabelsAsync(ids, cancellationToken) : null;

    /// <summary>Una entrada de auditoría, sin sus cambios.</summary>
    internal sealed class Row
    {
        public AuditAction Action { get; init; }
        public string EntityType { get; init; } = string.Empty;
        public Guid? ActorUserId { get; init; }
        public AuditActorKind ActorKind { get; init; }
        public DateTime OccurredAtUtc { get; init; }
    }
}
