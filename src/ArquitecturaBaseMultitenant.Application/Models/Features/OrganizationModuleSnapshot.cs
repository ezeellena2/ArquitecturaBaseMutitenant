using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>Una fila del catálogo instalado con solo datos de la organización activa y el último pedido sin información interna.</summary>
public sealed record OrganizationModuleSnapshot(FeatureDefinition Module, string Name, string Description, string WhenOff,
    bool Offered, bool Emergency, IReadOnlyList<TenantFeatureRow> Grants, OrganizationModuleRequestResponse? Request,
    string TimeZoneId);
