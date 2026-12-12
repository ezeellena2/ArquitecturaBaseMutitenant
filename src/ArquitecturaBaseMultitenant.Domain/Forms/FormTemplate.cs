using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public enum FormTemplateState { Draft, Published, Retired }

/// <summary>La edición se conserva en el borrador. Las organizaciones leen solo una versión publicada.</summary>
public sealed class FormTemplate : Entity, IGlobalSecurityAudited, IVersioned
{
    private FormTemplate() { }
    SecurityEventType IGlobalSecurityAudited.SecurityEventType => SecurityEventType.PlatformSettingsChanged;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => null;

    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public Guid CategoryId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public FormTemplateState State { get; private set; }
    public string Draft { get; private set; } = null!;
    public Guid? PublishedVersionId { get; private set; }
    public Guid? PublishedCategoryId { get; private set; }
    public DateTime? LastPublishedAtUtc { get; private set; }
    public bool HasUnpublishedChanges { get; private set; }
    /// <summary>Cuándo se guardó el borrador por última vez; publicar y retirar no lo cambian. Nulo en las anteriores a la columna.</summary>
    public DateTime? DraftSavedAtUtc { get; private set; }
    public DateTime? RetiredAtUtc { get; private set; }
    public Guid? RetiredByUserId { get; private set; }
    public string? RetirementReason { get; private set; }

    public static Result<FormTemplate> Create(string? name, Guid categoryId)
    {
        if (categoryId == Guid.Empty) throw new ArgumentException("A category is required.", nameof(categoryId));
        var label = name?.Trim();
        if (string.IsNullOrEmpty(label)) return FormTemplateErrors.Incomplete;
        if (label.Length > FormsTextLimits.FormName) return FormTemplateErrors.Invalid;
        return new FormTemplate
        {
            Name = label,
            CategoryId = categoryId,
            Draft = FormTemplatePackage.Empty(label).Json,
            HasUnpublishedChanges = true,
        };
    }

    public Result SaveDraft(FormTemplatePackage draft, Guid categoryId, FormTemplateVersion? current, DateTime savedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (savedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("The save instant must be UTC.", nameof(savedAtUtc));
        if (categoryId == Guid.Empty) throw new ArgumentException("A category is required.", nameof(categoryId));
        RequireCurrentVersion(current);
        if (draft.Name.Length > FormsTextLimits.FormName) return FormTemplateErrors.Invalid;
        if (FormTemplatePackage.Read(Draft).ContentHash != draft.ContentHash) Draft = draft.Json;
        Name = draft.Name;
        // Las plantillas publicadas antes de agregar la columna siguen mostrando su última categoría vigente.
        if (current is not null) PublishedCategoryId ??= CategoryId;
        CategoryId = categoryId;
        HasUnpublishedChanges = draft.ContentHash != current?.ContentHash || CategoryId != PublishedCategoryId;
        DraftSavedAtUtc = savedAtUtc;
        return Result.Success();
    }

    public int NextVersionNumber(FormTemplateVersion? current)
    {
        RequireCurrentVersion(current);
        if (current is null) return 1;
        return HasUnpublishedChanges ? checked(current.Number + 1) : current.Number;
    }

    public Result<FormTemplatePublication> Publish(FormTemplateVersion? current, string? reason, Guid operatorId, DateTime atUtc)
    {
        var number = NextVersionNumber(current);
        if (string.IsNullOrWhiteSpace(reason)) return FormTemplateErrors.ReasonRequired;
        if (reason.Trim().Length > TextLimits.Description) return FormTemplateErrors.Invalid;
        if (State == FormTemplateState.Published && !HasUnpublishedChanges) return FormTemplateErrors.NothingToPublish;

        var version = current?.Number == number ? null
            : FormTemplateVersion.Seal(Id, number, FormTemplatePackage.Read(Draft), operatorId, reason.Trim(), atUtc);
        PublishedVersionId = version?.Id ?? current!.Id;
        PublishedCategoryId = CategoryId;
        State = FormTemplateState.Published;
        LastPublishedAtUtc = atUtc;
        HasUnpublishedChanges = false;
        RetiredAtUtc = null;
        RetiredByUserId = null;
        RetirementReason = null;
        return new FormTemplatePublication(number, version);
    }

    public Result<FormTemplatePublication> Republish(FormTemplateVersion current, string? reason, Guid operatorId, DateTime atUtc) =>
        State == FormTemplateState.Retired ? Publish(current, reason, operatorId, atUtc) : FormTemplateErrors.NotPublished;

    public Result Retire(string? reason, Guid operatorId, DateTime atUtc)
    {
        if (string.IsNullOrWhiteSpace(reason)) return FormTemplateErrors.ReasonRequired;
        var label = reason.Trim();
        if (label.Length > TextLimits.Description) return FormTemplateErrors.Invalid;
        if (State != FormTemplateState.Published) return FormTemplateErrors.NotPublished;
        State = FormTemplateState.Retired;
        RetiredAtUtc = atUtc;
        RetiredByUserId = operatorId;
        RetirementReason = label;
        return Result.Success();
    }

    private void RequireCurrentVersion(FormTemplateVersion? current)
    {
        if (PublishedVersionId != current?.Id || (current is not null && current.TemplateId != Id))
            throw new ArgumentException("The version must be the latest one for this template.", nameof(current));
    }
}

public sealed record FormTemplatePublication(int Number, FormTemplateVersion? VersionToAdd);
