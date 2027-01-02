using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Infrastructure.RequestContext;

/// <summary>
/// La organización en la que está trabajando este flujo, sin importar qué ámbito la fijó. Solo diagnóstica: sirve para saber de quién
/// es una falla. Nunca autoriza ni filtra, que es tarea de <c>ITenantContext</c>.
/// </summary>
internal static class AmbientTenant
{
    private static readonly AsyncLocal<Binding?> Slot = new();

    internal static Binding? Current => Slot.Value;

    /// <summary>Devuelve la anterior, para reponerla al salir del ámbito.</summary>
    internal static Binding? Replace(Binding? next)
    {
        var previous = Slot.Value;
        // Un ámbito técnico puede no indicar la clase. Se conserva la ya confirmada de la misma organización.
        Slot.Value = next is { Kind: null } && previous?.Id == next.Id ? previous : next;
        return previous;
    }

    internal sealed record Binding(Guid Id, TenantKind? Kind);
}
