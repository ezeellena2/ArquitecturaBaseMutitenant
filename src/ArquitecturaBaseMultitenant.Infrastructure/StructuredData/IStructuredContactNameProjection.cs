namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>Nombres de contacto componibles en una consulta SQL que ya impone el alcance del recurso.</summary>
internal interface IStructuredContactNameProjection
{
    IQueryable<StructuredContactNameRow> Names(Guid tenantId);
}

internal sealed record StructuredContactNameRow
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
}
