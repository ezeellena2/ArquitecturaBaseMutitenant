using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Los valores de los datos de una persona en la organización (E16): una fila por miembro, con su propia versión, y en
/// <see cref="Values"/> un mapa de la identidad de cada dato (<see cref="FormPersonDataDefinition"/>) a su texto o a la identidad
/// de su opción. Son de la organización y del miembro, nunca de la cuenta (42), y se borran con la membresía. Que el dato exista,
/// esté activo y que el valor sea un texto de hasta 300 o una opción activa de su fuente lo comprueba el servicio; una opción que
/// después se da de baja se conserva y sigue filtrando.
/// </summary>
public sealed class FormPersonDataValues : Entity, ITenantOwned, IAuditable, IVersioned, IGrowsWithoutBound
{
    /// <summary>La columna de una fila sin ningún valor: la de quien se los vaciaron todos.</summary>
    public const string EmptyValues = "{}";

    private FormPersonDataValues() { }
    public Guid TenantId { get; private set; }
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public Guid MemberId { get; private set; }
    /// <summary>Los valores como jsonb: de la identidad de cada dato a su texto o a la identidad de su opción.</summary>
    public string Values { get; private set; } = EmptyValues;

    /// <summary>La fila de una persona que todavía no tiene valores.</summary>
    public static FormPersonDataValues Create(Guid memberId)
    {
        if (memberId == Guid.Empty) throw new ArgumentException("The member is required.", nameof(memberId));
        return new FormPersonDataValues { MemberId = memberId };
    }

    /// <summary>Los valores guardados, por la identidad de cada dato.</summary>
    public IReadOnlyDictionary<Guid, string> ReadValues() =>
        JsonSerializer.Deserialize<Dictionary<Guid, string>>(Values) ?? [];

    /// <summary>
    /// Aplica un cambio por delta: un dato ausente se conserva, <c>null</c> lo limpia y un texto lo reemplaza. Si nada cambió, la
    /// columna no cambia, así guardar sin cambios no escribe ni audita (concurrencia). Devuelve si cambió algo.
    /// </summary>
    /// <param name="delta">Los valores ya validados por el servicio, por la identidad de cada dato.</param>
    public bool Apply(IReadOnlyDictionary<Guid, string?> delta)
    {
        ArgumentNullException.ThrowIfNull(delta);
        var values = new Dictionary<Guid, string>(ReadValues());
        var changed = false;
        foreach (var (personDataId, value) in delta)
        {
            if (personDataId == Guid.Empty) throw new ArgumentException("A value needs its data item.", nameof(delta));
            if (value is null)
            {
                changed |= values.Remove(personDataId);
                continue;
            }

            if (string.IsNullOrWhiteSpace(value) || value.Length > FormsTextLimits.PersonDataText)
                throw new ArgumentException("A value is empty or too long.", nameof(delta));
            if (values.TryGetValue(personDataId, out var current) && string.Equals(current, value, StringComparison.Ordinal)) continue;
            values[personDataId] = value;
            changed = true;
        }

        if (changed) Values = JsonSerializer.Serialize(values.OrderBy(pair => pair.Key).ToDictionary());
        return changed;
    }
}
