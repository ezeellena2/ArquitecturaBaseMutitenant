namespace ArquitecturaBaseMultitenant.Application.Models.Branding;

/// <summary>Selección completa y versión leída. Un color en null significa Automático.</summary>
public sealed record UpdateOrganizationBrandRequest(OrganizationBrandColorsResponse? Colors, string? Font, uint? Version)
{
    public override string ToString() => nameof(UpdateOrganizationBrandRequest);
}
