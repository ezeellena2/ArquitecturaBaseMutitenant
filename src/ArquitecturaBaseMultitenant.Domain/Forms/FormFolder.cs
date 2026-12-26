using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Carpeta privada de la organización para ordenar formularios y catálogos en dos niveles (E26, decisiones 231, 265 e IW1-B).
/// Solo ordena: nunca otorga ni quita permisos. Lleva un único emoji opcional (<see cref="FormIcon.Folder"/> por defecto) en
/// ambos niveles. <see cref="IsRoot"/> y <see cref="ParentIsRoot"/> respaldan en PostgreSQL los dos niveles y la ausencia de
/// ciclos sin triggers.
/// </summary>
public sealed class FormFolder : Entity, ITenantOwned, IAuditable, IVersioned
{
    public const int MaxPerOrganization = 500;
    public const int MaxDepth = 2;

    private FormFolder() { }

    public Guid TenantId { get; private set; }
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public Guid? ParentFolderId { get; private set; }
    public bool IsRoot { get; private set; } = true;
    public bool? ParentIsRoot { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string NameNormalized { get; private set; } = string.Empty;
    public string? Icon { get; private set; }
    public string? SystemKey { get; private set; }

    public string ShownIcon => Icon ?? FormIcon.Folder;

    public static Result<FormFolder> Create(Guid? parentFolderId, string? name, string? icon = null, string? systemKey = null)
    {
        if (CleanName(name) is not { } clean) return InvalidName();
        if (icon is not null && !FormIcon.IsValid(icon)) return FormFolderErrors.IconInvalid;
        if (systemKey is not null && (parentFolderId is not null || !IsValidSystemKey(systemKey)))
            throw new ArgumentException("A system folder key must be valid and belong to a root folder.", nameof(systemKey));

        var isRoot = parentFolderId is null;
        return new FormFolder
        {
            ParentFolderId = parentFolderId,
            IsRoot = isRoot,
            ParentIsRoot = isRoot ? null : true,
            Name = clean,
            NameNormalized = NormalizeName(clean),
            Icon = NormalizeIcon(icon),
            SystemKey = systemKey,
        };
    }

    public Result Update(string? name, string? icon, bool replaceIcon)
    {
        if (CleanName(name) is not { } clean) return InvalidName();
        if (replaceIcon && icon is not null && !FormIcon.IsValid(icon)) return FormFolderErrors.IconInvalid;

        Name = clean;
        NameNormalized = NormalizeName(clean);
        if (replaceIcon) Icon = NormalizeIcon(icon);
        return Result.Success();
    }

    public Result MoveTo(Guid? parentFolderId, string? icon, bool replaceIcon)
    {
        if (SystemKey is not null) return FormFolderErrors.SystemProtected;
        if (parentFolderId == Id) return FormFolderErrors.CannotMoveIntoSelf;
        if (replaceIcon && icon is not null && !FormIcon.IsValid(icon)) return FormFolderErrors.IconInvalid;

        ParentFolderId = parentFolderId;
        IsRoot = parentFolderId is null;
        ParentIsRoot = IsRoot ? null : true;
        if (replaceIcon) Icon = NormalizeIcon(icon);
        return Result.Success();
    }

    public void AssignSystemKey(string systemKey)
    {
        if (!IsRoot || SystemKey is not null || !IsValidSystemKey(systemKey))
            throw new InvalidOperationException("The folder cannot take this system key.");
        SystemKey = systemKey;
    }

    public static string NormalizeName(string name) => IdentifierNormalizer.NormalizeNameKey(name);

    /// <summary>La clave que una plantilla estándar da a su carpeta: minúsculas, números, punto y guion.</summary>
    public static bool IsValidSystemKey(string? systemKey) =>
        systemKey is { Length: >= 1 and <= FormsTextLimits.FolderSystemKey }
        && systemKey.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '.' or '-');

    private static string? CleanName(string? name)
    {
        var clean = name?.Trim();
        if (string.IsNullOrEmpty(clean) || clean.Length > FormsTextLimits.FolderName || !FormIcon.IsStorable(clean))
            return null;
        return clean;
    }

    private static string? NormalizeIcon(string? icon) =>
        string.IsNullOrEmpty(icon) || icon == FormIcon.Folder ? null : icon;

    private static ValidationError InvalidName() =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["name"] = [ValidationError.ErrorCode] });

    public override string ToString() => $"FormFolder {{ Id = {Id}, Version = {Version} }}";
}
