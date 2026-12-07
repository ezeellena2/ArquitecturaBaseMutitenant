using System.Text;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Un formulario de la organización y su borrador editable (E14, §3 y §4). Su versión de concurrencia (<see cref="Version"/>) cambia
/// únicamente al editar el borrador; la versión activa, el bloqueo del prefijo y la numeración de respuestas viven aparte en
/// <see cref="FormDefinitionState"/> (T7). Borrarlo es lógico (E17, <see cref="ISoftDeletable"/>): sale de toda lectura, pero su
/// prefijo queda reservado dentro de la organización, porque el índice único no se filtra.
/// </summary>
public sealed class FormDefinition : Entity, ITenantOwned, IAuditable, IVersioned, ISoftDeletable
{
    public const string DefaultPrefixRoot = "FRM";
    private const int MaxSuggestedPrefixLetters = 3;

    private FormDefinition() { }

    public Guid TenantId { get; private set; }
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public bool IsDeleted { get; private set; }
    public DateTime? DeletedAtUtc { get; private set; }
    public Guid? DeletedBy { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Prefix { get; private set; } = string.Empty;
    public FormAudience Audience { get; private set; }
    /// <summary>El borrador como jsonb (<see cref="FormDraft"/>).</summary>
    public string Draft { get; private set; } = FormDraft.Empty().ToJson();

    private string? _readDraftJson;
    private FormDraft? _readDraft;

    public static Result<FormDefinition> Create(string? name, string prefix, FormAudience audience, string? submitLabel,
        IReadOnlyList<FormDraftQuestionInput> questions, IReadOnlyList<FormDraftTitleInput> titles)
    {
        var cleanName = CleanName(name);
        if (!IsValidPrefix(prefix)) return FormDefinitionErrors.PrefixInvalid;

        var built = FormDraft.Build(current: null, audience, submitLabel, questions, titles, publishedFieldIds: null);
        if (built.IsFailure) return built.Error;

        var draftJson = built.Value.ToJson();
        return new FormDefinition
        {
            Name = cleanName,
            Prefix = prefix,
            Audience = audience,
            Draft = draftJson,
            _readDraftJson = draftJson,
            _readDraft = built.Value,
        };
    }

    public Result<FormDraftSaveResult> SaveDraft(string? name, string prefix, FormAudience audience, string? submitLabel,
        IReadOnlyList<FormDraftQuestionInput> questions, IReadOnlyList<FormDraftTitleInput> titles, bool isPrefixLocked,
        IReadOnlySet<Guid>? publishedFieldIds = null)
    {
        var cleanName = CleanName(name);
        var current = ReadDraft();

        var prefixResult = ValidatePrefixChange(prefix, isPrefixLocked);
        if (prefixResult.IsFailure) return prefixResult.Error;

        var built = FormDraft.Build(current, audience, submitLabel, questions, titles, publishedFieldIds);
        if (built.IsFailure) return built.Error;

        var nextJson = built.Value.ToJson();
        var currentJson = current.ToJson();
        var changed = false;

        if (!string.Equals(Name, cleanName, StringComparison.Ordinal))
        {
            Name = cleanName;
            changed = true;
        }

        if (!string.Equals(Prefix, prefix, StringComparison.Ordinal))
        {
            Prefix = prefix;
            changed = true;
        }

        if (Audience != audience)
        {
            Audience = audience;
            changed = true;
        }

        if (!string.Equals(currentJson, nextJson, StringComparison.Ordinal))
        {
            Draft = nextJson;
            _readDraftJson = nextJson;
            _readDraft = built.Value;
            changed = true;
        }

        return new FormDraftSaveResult(_readDraft ?? built.Value, changed);
    }

    public Result ChangePrefix(string prefix, bool isPrefixLocked)
    {
        var check = ValidatePrefixChange(prefix, isPrefixLocked);
        if (check.IsFailure) return check;
        if (!string.Equals(Prefix, prefix, StringComparison.Ordinal)) Prefix = prefix;
        return Result.Success();
    }

    public FormDraft ReadDraft()
    {
        if (!ReferenceEquals(_readDraftJson, Draft) || _readDraft is null)
        {
            _readDraft = FormDraft.FromJson(Draft);
            _readDraftJson = Draft;
        }

        return _readDraft;
    }

    public string ComputeContentHash() => ReadDraft().ComputeContentHash(Name);

    /// <summary>Formato de prefijo: <c>^[A-Z][A-Z0-9]{0,11}$</c> (§3).</summary>
    public static bool IsValidPrefix(string? prefix) =>
        prefix is { Length: >= 1 and <= FormsTextLimits.FormPrefix }
        && char.IsAsciiLetterUpper(prefix[0])
        && prefix.All(character => char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character));

    /// <summary>
    /// Propone un prefijo libre desde el nombre (letras sin acentos en mayúsculas, hasta 3, o <c>FRM</c> si no hay letras, y un
    /// número si ya está tomado en la organización, §4).
    /// </summary>
    public static string SuggestPrefix(string? name, IReadOnlySet<string>? taken = null)
    {
        var root = PrefixRoot(name);
        if (taken is null || !taken.Contains(root)) return root;

        for (var number = 2; ; number++)
        {
            var suffix = FormCatalogValueText.Number(number);
            var headLength = Math.Min(root.Length, FormsTextLimits.FormPrefix - suffix.Length);
            var candidate = root[..headLength] + suffix;
            if (!taken.Contains(candidate)) return candidate;
        }
    }

    private static string PrefixRoot(string? name)
    {
        var folded = IdentifierNormalizer.FoldDiacritics(name);
        var builder = new StringBuilder(MaxSuggestedPrefixLetters);
        foreach (var character in folded)
        {
            if (!char.IsAsciiLetterLower(character)) continue;
            builder.Append(char.ToUpperInvariant(character));
            if (builder.Length == MaxSuggestedPrefixLetters) break;
        }

        return builder.Length == 0 ? DefaultPrefixRoot : builder.ToString();
    }

    private Result ValidatePrefixChange(string? prefix, bool isPrefixLocked)
    {
        if (!IsValidPrefix(prefix)) return FormDefinitionErrors.PrefixInvalid;
        if (isPrefixLocked && !string.Equals(Prefix, prefix, StringComparison.Ordinal))
            return FormDefinitionErrors.PrefixLocked;
        return Result.Success();
    }

    private static string CleanName(string? name)
    {
        var clean = (name ?? string.Empty).Trim();
        if (clean.Length > FormsTextLimits.FormName)
            throw new ArgumentException("The form name exceeds its maximum length.", nameof(name));
        return clean;
    }
}
