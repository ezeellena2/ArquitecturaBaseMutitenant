namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>
/// Una página de las versiones de una definición que ya no se usan. <see cref="Next"/> dice desde dónde sigue la siguiente, también si
/// en esta no había ninguna, y es <c>null</c> en la última.
/// </summary>
public sealed record StructuredRetiredVersions(IReadOnlyList<Guid> VersionIds, Guid? Next)
{
    public static StructuredRetiredVersions None { get; } = new([], null);
}
