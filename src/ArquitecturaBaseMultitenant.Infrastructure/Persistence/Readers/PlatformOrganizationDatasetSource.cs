using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>
/// El dataset <c>organizations@1</c> de Plataforma (ADR 0074, pilar 2): una fila por organización, con lo que muestra la pantalla
/// «Organizaciones». Cuenta por estado, origen y fecha de alta. No trae nombres, Dueños ni nada de adentro de una organización, y
/// los espacios personales quedan afuera.
/// </summary>
internal sealed class PlatformOrganizationDatasetSource(ApplicationDbContext context)
    : ReportDatasetQuery<PlatformOrganizationDatasetSource.Row>, IReportDatasetSource
{
    internal static readonly ReportDatasetDefinition Organizations = new()
    {
        Key = "organizations",
        Version = 1,
        Access = Access.Platform,
        Permissions = [PlatformPermissions.Tenants.Read],
        Exposure = CapabilityExposure.PlatformWithoutPeople
            .Without(CapabilityChannel.WhatsApp, "El operador requiere la vinculación de Plataforma de E5.")
            .Without(CapabilityChannel.Mcp, "El operador requiere E5 y la autorización personal de P5."),
        Routes = ["GET api/platform/tenants/paged", "GET api/platform/tenants/filter-counts"],
        Screen = "platform.organizations",
        Dimensions =
        [
            ReportDimension.Choice("status", ReportDimensionType.Enum),
            ReportDimension.Choice("source", ReportDimensionType.Enum),
            ReportDimension.Instant("created_at"),
        ],
        Metrics = [new ReportMetric("count", ReportMetricKind.Count)],
    };

    public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } = [Organizations];

    public override string DatasetId => Organizations.Id;

    protected override IReadOnlyDictionary<string, LambdaExpression> Fields { get; } = new Dictionary<string, LambdaExpression>
    {
        ["status"] = Field(row => row.Status),
        ["source"] = Field(row => row.Source),
        ["created_at"] = Field(row => row.CreatedAtUtc),
    };

    protected override IQueryable<Row> Query() => context.Tenants.AsNoTracking()
        .Where(tenant => tenant.Kind == TenantKind.Business)
        .Select(tenant => new Row { Status = tenant.Status, Source = tenant.RegistrationSource, CreatedAtUtc = tenant.CreatedAtUtc });

    /// <summary>Una organización, sin su nombre.</summary>
    internal sealed class Row
    {
        public TenantStatus Status { get; init; }
        public TenantRegistrationSource Source { get; init; }
        public DateTime? CreatedAtUtc { get; init; }
    }
}
