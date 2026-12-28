using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// El dataset <c>form_catalogs@1</c> (ADR 0074, pilar 2) del módulo Formularios: los catálogos de la organización, uno por fila.
/// El estado es el de alta o baja que filtra la pantalla; «Opciones» suma las opciones de los catálogos a mano, como la columna
/// de la lista (los de miembros o contactos no tienen cuenta). Se va con el módulo, con sus textos.
/// </summary>
internal sealed class FormCatalogDatasetSource(ApplicationDbContext context, ITenantContext tenantContext)
    : ReportDatasetQuery<FormCatalogDatasetSource.Row>, IReportDatasetSource
{
    internal static readonly ReportDatasetDefinition Catalogs = new()
    {
        Key = "form_catalogs",
        Version = 1,
        Access = Access.Business,
        Permissions = [Permissions.Forms.CatalogsRead],
        Exposure = CapabilityExposure.Organization,
        Routes = ["GET api/organization/forms/catalogs"],
        Screen = "business.forms.catalogs",
        Module = "forms",
        Dimensions =
        [
            ReportDimension.Choice("status", ReportDimensionType.Enum),
            ReportDimension.Choice("source", ReportDimensionType.Enum),
            ReportDimension.Instant("created_at"),
        ],
        Metrics = [new ReportMetric("count", ReportMetricKind.Count), new ReportMetric("options", ReportMetricKind.Sum, Of: "options")],
        Texts = FormsTexts.ResourceManager,
    };

    public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } = [Catalogs];

    public override string DatasetId => Catalogs.Id;

    protected override IReadOnlyDictionary<string, LambdaExpression> Fields { get; } = new Dictionary<string, LambdaExpression>
    {
        ["status"] = Field(row => row.Status),
        ["source"] = Field(row => row.Source),
        ["created_at"] = Field(row => row.CreatedAtUtc),
        ["options"] = Field(row => row.OptionsCount),
    };

    protected override IQueryable<Row> Query()
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormCatalog>().AsNoTracking().Where(catalog => catalog.TenantId == tenantId).Select(catalog => new Row
        {
            Status = catalog.IsActive ? CatalogStatus.Active : CatalogStatus.Inactive,
            Source = catalog.Source,
            CreatedAtUtc = catalog.CreatedAtUtc,
            OptionsCount = catalog.Source == FormCatalogSource.Manual
                ? context.Set<FormCatalogItem>().Count(item => item.TenantId == tenantId && item.CatalogId == catalog.Id)
                : null,
        });
    }

    /// <summary>De alta o dado de baja, como el filtro de la pantalla.</summary>
    internal enum CatalogStatus
    {
        Active,
        Inactive,
    }

    /// <summary>Un catálogo, sin sus opciones.</summary>
    internal sealed class Row
    {
        public CatalogStatus Status { get; init; }
        public FormCatalogSource Source { get; init; }
        public DateTime CreatedAtUtc { get; init; }
        public int? OptionsCount { get; init; }
    }
}
