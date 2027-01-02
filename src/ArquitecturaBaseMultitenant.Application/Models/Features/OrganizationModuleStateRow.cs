using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>Una fila del catálogo instalado con solo datos de la organización activa y el último pedido sin información interna.</summary>
public sealed record OrganizationModuleStateRow(FeatureDefinition Module, string Name, string Description, string WhenOff,
    bool Offered, bool Emergency, IReadOnlyList<TenantFeatureRow> Grants, OrganizationModuleRequestResponse? Request,
    string TimeZoneId)
{
    public bool AllowsRequest { get; init; } = true;
    public bool AllowsTrial { get; init; }
    public int TrialDays { get; init; }
    public ModuleTrialResponse? Trial { get; init; }
    public ModulePublishedPriceRow? CurrentPrice { get; init; }
    public ModulePublishedPriceRow? NextPrice { get; init; }
}
