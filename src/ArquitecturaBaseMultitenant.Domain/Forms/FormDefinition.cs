using System.Text;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Un formulario de la organización y su borrador editable (E14, §3 y §4). Su versión de concurrencia (<see cref="Version"/>) cambia
/// al editar el borrador o su emoji; la versión activa, el bloqueo del prefijo y la numeración de respuestas viven aparte en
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
    public string? Icon { get; private set; }
    public string Prefix { get; private set; } = string.Empty;
    public FormAudience Audience { get; private set; }
    public bool AppOnly { get; private set; }
    public string? OfferWhen { get; private set; }
    public bool? AutoLoad { get; private set; }
    public Guid? SourceTemplateId { get; private set; }
    public int? SourceTemplateVersion { get; private set; }
    /// <summary>El borrador como jsonb (<see cref="FormDraft"/>).</summary>
    public string Draft { get; private set; } = FormDraft.Empty().ToJson();

    private string? _readDraftJson;
    private FormDraft? _readDraft;

    /// <summary>Cambia la marca del formulario según su estado vigente, sin tocar el contenido publicado.</summary>
    public Result ChangeIcon(FormDefinitionState state, string? icon)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (IsDeleted || state.DefinitionId != Id || state.TenantId != TenantId) return FormDefinitionErrors.NotFound;
        if (state.IsDeactivated) return FormDefinitionErrors.AlreadyDeactivated;
        if (icon is not null && !FormIcon.IsValid(icon)) return FormIconErrors.Invalid;
        Icon = icon;
        return Result.Success();
    }

    public static Result<FormDefinition> Create(string? name, string prefix, FormAudience audience, string? submitLabel,
        IReadOnlyList<FormDraftQuestionInput> questions, IReadOnlyList<FormDraftTitleInput> titles, FormReading? reading = null)
    {
        var cleanName = CleanName(name);
        if (!IsValidPrefix(prefix)) return FormDefinitionErrors.PrefixInvalid;

        var built = FormDraft.Build(current: null, audience, submitLabel, questions, titles, publishedFieldIds: null);
        if (built.IsFailure) return built.Error;

        if (reading is null) return New(cleanName, prefix, audience, built.Value);
        var mapped = FormReadingPolicy.ResolveClientFields(reading, questions, built.Value.Questions);
        var checkedReading = FormReadingPolicy.Validate(mapped, built.Value, null);
        return checkedReading.IsFailure ? checkedReading.Error : New(cleanName, prefix, audience, built.Value with { Reading = checkedReading.Value });
    }

    /// <summary>
    /// La copia de un formulario (E17): nace en borrador con el borrador del original tal cual, con sus identidades (un
    /// <c>FieldId</c> vale solo dentro de su formulario), sus catálogos, su presentación, sus filtros por destinatario, sus títulos,
    /// para quién es y su botón. No exige que esté completo: eso se comprueba al publicar.
    /// </summary>
    public static Result<FormDefinition> CreateCopy(string? name, string prefix, FormDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return CreateDraftCopy(name, prefix, draft with { SourceTemplateCatalogs = null });
    }

    public static Result<FormDefinition> CreateFromTemplate(string? name, string prefix, FormDraft draft,
        Guid templateId, int templateVersion)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (templateId == Guid.Empty) throw new ArgumentException("A template is required.", nameof(templateId));
        ArgumentOutOfRangeException.ThrowIfLessThan(templateVersion, 1);
        var created = CreateDraftCopy(name, prefix, draft with { AppOnly = false });
        if (created.IsFailure) return created.Error;
        created.Value.SourceTemplateId = templateId;
        created.Value.SourceTemplateVersion = templateVersion;
        return created;
    }

    private static Result<FormDefinition> CreateDraftCopy(string? name, string prefix, FormDraft draft)
    {
        var cleanName = CleanName(name);
        return IsValidPrefix(prefix) ? New(cleanName, prefix, draft.Audience, draft) : FormDefinitionErrors.PrefixInvalid;
    }

    private static FormDefinition New(string name, string prefix, FormAudience audience, FormDraft draft)
    {
        var draftJson = draft.ToJson();
        return new FormDefinition
        {
            Name = name,
            Prefix = prefix,
            Audience = audience,
            AppOnly = draft.AppOnly,
            Draft = draftJson,
            _readDraftJson = draftJson,
            _readDraft = draft,
        };
    }

    public Result<FormDraftSaveResult> SaveDraft(string? name, string prefix, FormAudience audience, string? submitLabel,
        IReadOnlyList<FormDraftQuestionInput> questions, IReadOnlyList<FormDraftTitleInput> titles, bool isPrefixLocked,
        IReadOnlySet<Guid>? publishedFieldIds = null, bool? appOnly = null,
        bool readingSupplied = false, FormReading? reading = null)
    {
        var cleanName = CleanName(name);
        var current = ReadDraft();

        var prefixResult = ValidatePrefixChange(prefix, isPrefixLocked);
        if (prefixResult.IsFailure) return prefixResult.Error;

        var built = FormDraft.Build(current, audience, submitLabel, questions, titles, publishedFieldIds, appOnly ?? current.AppOnly);
        if (built.IsFailure) return built.Error;

        var next = built.Value;
        if (readingSupplied && reading is not null)
        {
            var mapped = FormReadingPolicy.ResolveClientFields(reading, questions, next.Questions);
            var validated = FormReadingPolicy.Validate(mapped, next, current.Reading);
            if (validated.IsFailure) return validated.Error;
            var configured = validated.Value;
            next = next with
            {
                Reading = configured with
                {
                    WrittenByAi = current.Reading is { WrittenByAi: true } old
                && string.Equals(old.Recognition, configured.Recognition, StringComparison.Ordinal)
                }
            };
        }
        else if (readingSupplied)
        {
            if (current.Reading?.Fields.Any(field => field.LockedValidations is { Count: > 0 }) == true)
                return FormDraftErrors.ReadingInvalid("reading");
            next = next with { Reading = null };
        }
        else
        {
            next = next with { Reading = FormReadingPolicy.KeepForExistingFields(current.Reading, next.Questions) };
        }

        var nextJson = next.ToJson();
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
            AppOnly = next.AppOnly;
            Draft = nextJson;
            _readDraftJson = nextJson;
            _readDraft = next;
            changed = true;
        }

        return new FormDraftSaveResult(_readDraft ?? next, changed);
    }

    public Result ChangePrefix(string prefix, bool isPrefixLocked)
    {
        var check = ValidatePrefixChange(prefix, isPrefixLocked);
        if (check.IsFailure) return check;
        if (!string.Equals(Prefix, prefix, StringComparison.Ordinal)) Prefix = prefix;
        return Result.Success();
    }

    public Result<bool> SetOfferWhen(string? text)
    {
        var value = string.IsNullOrWhiteSpace(text) ? null : text.Trim().Normalize(NormalizationForm.FormC);
        if (value?.Length > TextLimits.Description) return FormDefinitionErrors.OfferWhenTooLong;
        if (string.Equals(OfferWhen, value, StringComparison.Ordinal)) return false;
        OfferWhen = value;
        return true;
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

    public bool SetAutoLoad(bool enabled)
    {
        var changed = (AutoLoad ?? false) != enabled;
        if (changed) AutoLoad = enabled;
        return changed;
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
        return taken is null || !taken.Contains(root) ? root : NumberedPrefix(root, taken);
    }

    /// <summary>
    /// El prefijo que se propone para una copia (E17): el primero libre desde el del original, con un número (<c>VIS2</c>,
    /// <c>VIS3</c>…); <paramref name="taken"/> trae también los de los borrados, que siguen reservados.
    /// </summary>
    public static string SuggestCopyPrefix(string originalPrefix, IReadOnlySet<string> taken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(originalPrefix);
        ArgumentNullException.ThrowIfNull(taken);
        return NumberedPrefix(originalPrefix, taken);
    }

    private static string NumberedPrefix(string root, IReadOnlySet<string> taken)
    {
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
