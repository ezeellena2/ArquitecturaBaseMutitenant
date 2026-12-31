using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>
/// Cuenta los pedidos que conserva la organización, incluidos los privados, sin exponer títulos ni detalles.
/// Una integración y una cuenta eliminada no identifican a una persona en el reporte.
/// </summary>
internal sealed class HelpdeskRequestDatasetSource(ApplicationDbContext context, ITenantContext tenant, IUserDisplayNameReader people)
    : ReportDatasetQuery<HelpdeskRequestDatasetSource.Row>, IReportDatasetSource
{
    private const string Person = "person";

    private static readonly ReportDatasetDefinition Requests = new()
    {
        Key = "helpdesk_requests",
        Version = 1,
        Access = Access.Business,
        Module = HelpdeskFeature.Key,
        Permissions = [Permissions.Helpdesk.ReadAll],
        Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.WhatsApp,
            "El reporte de soporte requiere validar el acceso de la persona vinculada antes de entregarlo por WhatsApp."),
        Routes = ["GET api/organization/helpdesk/requests"],
        Screen = "business.helpdesk",
        SubjectDimension = Person,
        Dimensions =
        [
            ReportDimension.Choice("status", ReportDimensionType.Enum),
            ReportDimension.Choice("type", ReportDimensionType.Enum),
            ReportDimension.Choice("origin", ReportDimensionType.Enum),
            ReportDimension.Choice(Person, ReportDimensionType.Uuid),
            ReportDimension.Instant("created_at"),
        ],
        Metrics = [new ReportMetric("count", ReportMetricKind.Count)],
        Texts = HelpdeskTexts.ResourceManager,
    };

    public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } = [Requests];

    public override string DatasetId => Requests.Id;

    protected override IReadOnlyDictionary<string, LambdaExpression> Fields { get; } = new Dictionary<string, LambdaExpression>
    {
        ["status"] = Field(request => request.Status),
        ["type"] = Field(request => request.Improvement ? HelpdeskRequestType.Improvement : HelpdeskRequestType.Problem),
        ["origin"] = Field(request => request.Origin),
        [Person] = Field(request => request.AuthorId),
        ["created_at"] = Field(request => request.CreatedAtUtc),
    };

    protected override IQueryable<Row> Query()
    {
        var tenantId = tenant.RequiredTenantId;
        var requests = context.Set<HelpdeskRequest>().AsNoTracking().Where(request => request.TenantId == tenantId)
            .Select(request => new Row
            {
                Status = request.Status,
                Improvement = request.Type == HelpdeskRequestType.Improvement,
                Origin = request.Origin.ToString(),
                AuthorId = request.AuthorId,
                CreatedAtUtc = request.CreatedAtUtc,
            });
        var incidents = context.Set<HelpdeskIncidentSummary>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.Status != HelpdeskRequestStatus.Deleted)
            .Select(row => new Row
            {
                Status = row.Status,
                Improvement = false,
                Origin = "System",
                AuthorId = null,
                CreatedAtUtc = row.OccurredAtUtc,
            });
        return requests.Concat(incidents);
    }

    /// <summary>El origen Sistema solo existe en el reporte. No es un canal de alta del pedido.</summary>
    internal sealed class Row
    {
        public HelpdeskRequestStatus Status { get; init; }
        public bool Improvement { get; init; }
        public required string Origin { get; init; }
        public Guid? AuthorId { get; init; }
        public DateTime CreatedAtUtc { get; init; }
    }

    protected override async Task<IReadOnlyDictionary<Guid, string>?> NamesAsync(string dimension, IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken) =>
        dimension == Person ? await people.FindLabelsAsync(ids, cancellationToken) : null;
}
