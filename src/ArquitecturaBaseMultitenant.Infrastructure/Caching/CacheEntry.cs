namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// Una entrada del inventario de ADR 0052: su clave lógica con alcance (de <see cref="CacheKeys"/>), las etiquetas cuyas
/// generaciones entran en la clave física, su vencimiento (que sólo administra espacio) y si se guarda también un resultado
/// <see langword="null"/> (apagado en <c>s:&lt;slug&gt;</c> para no llenar Redis con subdominios inexistentes, KAN-470).
/// </summary>
internal sealed record CacheEntry(string Key, string[] Tags, TimeSpan Expiration, bool CacheNull = true);

/// <summary>
/// Lo que guarda Redis: la versión del esquema, las generaciones con las que se leyó y un DTO permitido. Un sobre de otro
/// esquema u otras generaciones se trata como un miss.
/// </summary>
internal sealed record CacheEnvelope<TValue>(int SchemaVersion, string Generations, TValue Value);
