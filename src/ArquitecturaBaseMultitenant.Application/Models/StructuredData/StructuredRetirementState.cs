namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>
/// En qué va el retiro de una versión en el canal externo (E17): <see cref="Pending"/> espera que venzan sus envíos,
/// <see cref="Uncertain"/> no se sabe si el canal la retiró, <see cref="Deprecated"/> ya no se manda ni se abre y
/// <see cref="NeedsAttention"/> no se pudo: el canal la rechazó cuatro veces, o pasaron unos tres días sin poder confirmarlo.
/// </summary>
public enum StructuredDeprecationState
{
    Pending,
    Uncertain,
    Deprecated,
    NeedsAttention,
}

/// <summary>
/// Lo que sabe el canal de una versión publicada (E17): sus envíos abiertos (sesiones vigentes o respuestas recibidas a tiempo y
/// todavía sin capturar), el vencimiento más lejano de esos envíos y, si se está retirando, en qué va el retiro y cuándo se
/// completó. <see cref="State"/> es <c>null</c> mientras la versión no se marcó retirada. Una versión sin un Flow no aparece.
/// </summary>
public sealed record StructuredRetirementState(
    Guid VersionId,
    int OpenSends,
    DateTime? LastExpiresAtUtc,
    StructuredDeprecationState? State,
    DateTime? DeprecatedAtUtc);
