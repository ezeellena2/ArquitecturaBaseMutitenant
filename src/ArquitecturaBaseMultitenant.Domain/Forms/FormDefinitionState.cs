using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// El estado operativo de un formulario, separado de <see cref="FormDefinition"/> para que publicar, capturar una respuesta o darlo de
/// baja no cambien el <c>xmin</c> del borrador ni provoquen un 409 falso a quien edita (E14, §3 y T7; E17, §Datos).
/// </summary>
public sealed class FormDefinitionState : ITenantOwned
{
    private FormDefinitionState() { }

    public Guid TenantId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public Guid? ActiveVersionId { get; private set; }
    public Guid? ActiveRuleSetId { get; private set; }
    public Guid? ActiveSuggestionSetId { get; private set; }
    public Guid? ActivePdfDesignId { get; private set; }
    public DateTime? PrefixLockedAtUtc { get; private set; }
    public int LastRecordNumber { get; private set; }
    /// <summary>Cuándo se dio de baja (E17); null si está activo. Activar una versión nueva, que es reactivarlo, lo limpia.</summary>
    public DateTime? DeactivatedAtUtc { get; private set; }
    /// <summary>Quién lo dio de baja: se conserva como la autoría, igual que los <c>*ByUserId</c> de la E14.</summary>
    public Guid? DeactivatedByUserId { get; private set; }

    public bool IsPrefixLocked => PrefixLockedAtUtc is not null;

    public bool IsDeactivated => DeactivatedAtUtc is not null;

    public static FormDefinitionState Create(Guid definitionId)
    {
        if (definitionId == Guid.Empty) throw new ArgumentException("A definition id is required.", nameof(definitionId));
        return new FormDefinitionState { DefinitionId = definitionId, LastRecordNumber = 0 };
    }

    public void LockPrefix(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(nowUtc));
        PrefixLockedAtUtc ??= nowUtc;
    }

    public void ActivateRules(Guid ruleSetId)
    {
        if (ruleSetId == Guid.Empty) throw new ArgumentException("A rule set id is required.", nameof(ruleSetId));
        ActiveRuleSetId = ruleSetId;
    }

    public void ActivateSuggestions(Guid suggestionSetId)
    {
        if (suggestionSetId == Guid.Empty) throw new ArgumentException("A suggestion set id is required.", nameof(suggestionSetId));
        ActiveSuggestionSetId = suggestionSetId;
    }

    public void ActivatePdfDesign(Guid designId)
    {
        if (designId == Guid.Empty) throw new ArgumentException("A PDF design id is required.", nameof(designId));
        ActivePdfDesignId = designId;
    }

    /// <summary>Activa una versión. Sobre un formulario dado de baja es reactivarlo: la baja se limpia en la misma UoW (E17).</summary>
    public void Activate(Guid versionId)
    {
        if (versionId == Guid.Empty) throw new ArgumentException("A version id is required.", nameof(versionId));
        ActiveVersionId = versionId;
        DeactivatedAtUtc = null;
        DeactivatedByUserId = null;
    }

    /// <summary>
    /// Da de baja el formulario (E17): guarda quién y cuándo, y conserva la versión activa, que usan la planilla y los envíos abiertos,
    /// y la numeración. Sin versión activa es <see cref="FormDefinitionErrors.NotPublished"/>; dos a la vez, bajo el bloqueo de esta
    /// fila, dan <see cref="FormDefinitionErrors.AlreadyDeactivated"/>.
    /// </summary>
    public Result Deactivate(Guid userId, DateTime nowUtc)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user id is required.", nameof(userId));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(nowUtc));
        if (ActiveVersionId is null) return FormDefinitionErrors.NotPublished;
        if (IsDeactivated) return FormDefinitionErrors.AlreadyDeactivated;

        DeactivatedAtUtc = nowUtc;
        DeactivatedByUserId = userId;
        return Result.Success();
    }

    public int IssueNextNumber()
    {
        LastRecordNumber = checked(LastRecordNumber + 1);
        return LastRecordNumber;
    }
}
