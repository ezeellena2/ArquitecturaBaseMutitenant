namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>
/// Cómo se suma el retiro de varias partes (E17): las WABA de una versión, en el canal, y las versiones de un formulario, en Forms.
/// Vive en el núcleo para que los dos módulos digan lo mismo: si uno cambiara el orden y el otro no, la versión diría un estado y el
/// formulario otro.
/// </summary>
public static class StructuredRetirementRules
{
    // Prima «No se pudo», después «Sin confirmar» y después «Pendiente».
    private static readonly StructuredDeprecationState[] Precedence =
    [
        StructuredDeprecationState.NeedsAttention,
        StructuredDeprecationState.Uncertain,
        StructuredDeprecationState.Pending,
    ];

    /// <summary>
    /// El estado de lo que suman <paramref name="parts"/>: el primero de la precedencia que aparezca; si no, <c>null</c> mientras alguna
    /// parte no se marcó retirada, y <see cref="StructuredDeprecationState.Deprecated"/> solo con todas deprecadas. Sin partes, <c>null</c>.
    /// </summary>
    public static StructuredDeprecationState? Combine(IEnumerable<StructuredDeprecationState?> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        StructuredDeprecationState?[] states = [.. parts];
        foreach (var state in Precedence)
            if (states.Contains(state)) return state;
        return states.Length == 0 || states.Any(state => state is null) ? null : StructuredDeprecationState.Deprecated;
    }
}
