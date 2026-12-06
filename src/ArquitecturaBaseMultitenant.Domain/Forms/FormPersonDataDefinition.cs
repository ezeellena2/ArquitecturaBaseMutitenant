using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Un dato de las personas de la organización, como «Zona» (E16): su nombre, su clave, su tipo (un texto o una opción de un catálogo
/// a mano) y su estado. Es de la organización y de cada miembro, nunca de la cuenta (42). Hasta <see cref="MaxActive"/> activos:
/// dar de baja uno libera su lugar, y reactivarlo vuelve a ocuparlo (105). La clave nace del nombre como la de un campo de la E13,
/// se escribe hasta guardar y después queda fija (130); no se repite en la organización, tampoco con uno dado de baja, y el nombre
/// tampoco. Los valores de cada persona (<see cref="FormPersonDataValues"/>) van por su identidad, no por la clave. Los textos los
/// valida el validador del pedido antes de llegar acá; que el catálogo sea a mano, activo y de la organización, que nadie lo use al
/// cambiarle el tipo o la fuente y qué valores se borran lo comprueba el servicio.
/// </summary>
public sealed class FormPersonDataDefinition : Entity, ITenantOwned, IAuditable, IVersioned
{
    /// <summary>Datos activos de una organización, igual para todas (42 y 105): los dados de baja no cuentan.</summary>
    public const int MaxActive = 20;

    private FormPersonDataDefinition() { }
    public Guid TenantId { get; private set; }
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public string Name { get; private set; } = string.Empty;
    /// <summary>El nombre sin distinguir mayúsculas, espacios en los extremos ni la forma Unicode, único en la organización.</summary>
    public string NameNormalized { get; private set; } = string.Empty;
    /// <summary>La clave (<c>^[a-z][a-z0-9_]{0,39}$</c>), fija desde el alta (130).</summary>
    public string Key { get; private set; } = string.Empty;
    public FormPersonDataType Type { get; private set; }
    /// <summary>El catálogo a mano de uno de tipo <see cref="FormPersonDataType.Catalog"/>; <c>null</c> en uno de texto.</summary>
    public Guid? CatalogId { get; private set; }
    /// <summary>Su lugar en la organización, después de todos los que ya existen; lo maneja el servidor.</summary>
    public int Position { get; private set; }
    public bool IsActive { get; private set; } = true;

    /// <summary>
    /// Crea un dato activo al final de la organización. Sin <paramref name="key"/>, la clave nace del nombre; escrita, tiene que
    /// tener su formato tal cual. <paramref name="organization"/> son todos los datos de la organización, también los dados de
    /// baja, leídos con el bloqueo de sus definiciones tomado (precisión 6).
    /// </summary>
    public static Result<FormPersonDataDefinition> Create(string name, string? key, FormPersonDataType type, Guid? catalogId,
        IReadOnlyCollection<FormPersonDataDefinition> organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (organization.Count(other => other.IsActive) >= MaxActive) return FormPersonDataErrors.TooMany;

        var trimmedName = TrimName(name);
        var fixedKey = key ?? FormCatalogField.KeyFromName(trimmedName);
        if (!FormCatalogField.IsValidKey(fixedKey)) return FormPersonDataErrors.KeyInvalid;
        if (!IsValidSource(type, catalogId)) return FormPersonDataErrors.SourceInvalid;
        var nameNormalized = IdentifierNormalizer.NormalizeKey(trimmedName);
        if (organization.Any(other => string.Equals(other.NameNormalized, nameNormalized, StringComparison.Ordinal)))
            return FormPersonDataErrors.NameDuplicate;
        if (organization.Any(other => string.Equals(other.Key, fixedKey, StringComparison.Ordinal))) return FormPersonDataErrors.KeyDuplicate;

        return new FormPersonDataDefinition
        {
            Name = trimmedName,
            NameNormalized = nameNormalized,
            Key = fixedKey,
            Type = type,
            CatalogId = catalogId,
            Position = organization.Count == 0 ? 0 : organization.Max(other => other.Position) + 1,
        };
    }

    /// <summary>
    /// Cambia el nombre, el tipo o el catálogo; la clave no cambia. Antes de cambiar el tipo o la fuente (<see cref="ChangesSource"/>),
    /// el servicio comprueba que ningún formulario lo use y que se confirmó borrar sus valores. <paramref name="organization"/> son
    /// todos los datos de la organización, como en <see cref="Create"/>, y puede incluir a este.
    /// </summary>
    public Result Change(string name, FormPersonDataType type, Guid? catalogId, IReadOnlyCollection<FormPersonDataDefinition> organization) =>
        Update(name, type, catalogId, IsActive, organization);

    /// <summary>
    /// Las reglas de <see cref="Update"/> sin cambiar nada: el tope de activos si vuelve a estar activo
    /// (<see cref="FormPersonDataErrors.TooMany"/>), la fuente según el tipo y el nombre que no repite el de otro dato. El servicio
    /// las decide antes de leer lo demás y de escribir (guardado.md: bloqueos, lecturas, reglas y escrituras).
    /// </summary>
    public Result CheckUpdate(string name, FormPersonDataType type, Guid? catalogId, bool isActive,
        IReadOnlyCollection<FormPersonDataDefinition> organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (isActive && !IsActive && organization.Count(other => other.IsActive && other.Id != Id) >= MaxActive)
            return FormPersonDataErrors.TooMany;
        if (!IsValidSource(type, catalogId)) return FormPersonDataErrors.SourceInvalid;
        var nameNormalized = IdentifierNormalizer.NormalizeKey(TrimName(name));
        return organization.Any(other => other.Id != Id && string.Equals(other.NameNormalized, nameNormalized, StringComparison.Ordinal))
            ? FormPersonDataErrors.NameDuplicate
            : Result.Success();
    }

    /// <summary>
    /// Cambia el nombre, el tipo, el catálogo y el estado de una vez, o nada si alguna regla de <see cref="CheckUpdate"/> no se
    /// cumple. Dar de baja no tiene tope; reactivar, sí.
    /// </summary>
    public Result Update(string name, FormPersonDataType type, Guid? catalogId, bool isActive,
        IReadOnlyCollection<FormPersonDataDefinition> organization)
    {
        var allowed = CheckUpdate(name, type, catalogId, isActive, organization);
        if (allowed.IsFailure) return allowed;

        Name = TrimName(name);
        NameNormalized = IdentifierNormalizer.NormalizeKey(Name);
        Type = type;
        CatalogId = catalogId;
        IsActive = isActive;
        return Result.Success();
    }

    /// <summary>Si el tipo o el catálogo pedidos no son los de hoy: los valores guardados dejan de servir y se borran.</summary>
    public bool ChangesSource(FormPersonDataType type, Guid? catalogId) => type != Type || catalogId != CatalogId;

    public void Deactivate() => IsActive = false;

    /// <summary>Vuelve a ocupar un lugar entre los activos: con <see cref="MaxActive"/> ya activos, no entra.</summary>
    /// <param name="organization">Todos los datos de la organización, como en <see cref="Create"/>; puede incluir a este.</param>
    public Result Reactivate(IReadOnlyCollection<FormPersonDataDefinition> organization) =>
        IsActive ? Result.Success() : Update(Name, Type, CatalogId, isActive: true, organization);

    private static string TrimName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        if (trimmed.Length > FormsTextLimits.PersonDataName) throw new ArgumentException("The name is too long.", nameof(name));
        return trimmed;
    }

    private static bool IsValidSource(FormPersonDataType type, Guid? catalogId) => type switch
    {
        FormPersonDataType.Text => catalogId is null,
        FormPersonDataType.Catalog => catalogId is { } id && id != Guid.Empty,
        _ => false,
    };
}
