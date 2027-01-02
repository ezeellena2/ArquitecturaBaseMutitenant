namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>Estado de cada módulo instalado para el catálogo de Plataforma.</summary>
public sealed record ModuleOfferRow(bool Offered, uint Version, ModuleOfferChange? LastChange, int OrganizationsOn, int PendingRequests,
    bool AllowsRequest = true, bool AllowsTrial = false);
