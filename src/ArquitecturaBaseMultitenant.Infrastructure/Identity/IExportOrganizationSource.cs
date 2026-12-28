namespace ArquitecturaBaseMultitenant.Infrastructure.Identity;

/// <summary>Proyección interna para unir en SQL las organizaciones de las copias personales a las de las membresías.</summary>
internal interface IExportOrganizationSource
{
    IQueryable<Guid> OrganizationIds(Guid userId, Guid personalId);
}
