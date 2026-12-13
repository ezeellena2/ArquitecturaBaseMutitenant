namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// La marca del turno vigente de cada organización y cola (ADR 0080 §2), compartida entre copias: un id y un vencimiento. Vive
/// en Redis; sin Redis, es de la copia (ADR 0058). Si Redis no responde, abre: se puede tomar y soltar no hace nada.
/// </summary>
internal interface IOrganizationTurnMarks
{
    /// <summary>
    /// Deja la marca de <paramref name="key"/> en <paramref name="turnId"/>, que corre en <paramref name="dueAt"/>, por
    /// <paramref name="expiry"/> si no hay otra o ya es suya (la renueva). Con <paramref name="replaceLater"/>, también si la
    /// otra corre después de <paramref name="dueAt"/>: un turno que se encola para antes reemplaza al agendado para más tarde,
    /// que al llegar termina sin trabajar. False si la tiene otro turno.
    /// </summary>
    Task<bool> TryHoldAsync(string key, Guid turnId, DateTimeOffset dueAt, bool replaceLater, TimeSpan expiry, CancellationToken ct);

    /// <summary>Borra la marca de <paramref name="key"/> solo si es de <paramref name="turnId"/>.</summary>
    Task ReleaseAsync(string key, Guid turnId, CancellationToken ct);
}
