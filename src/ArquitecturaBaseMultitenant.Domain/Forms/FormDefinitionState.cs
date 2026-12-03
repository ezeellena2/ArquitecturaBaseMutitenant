using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// El estado operativo de un formulario, separado de <see cref="FormDefinition"/> para que publicar o capturar una respuesta no
/// cambien el <c>xmin</c> del borrador ni provoquen un 409 falso a quien edita (E14, §3 y T7).
/// </summary>
public sealed class FormDefinitionState : ITenantOwned
{
    private FormDefinitionState() { }

    public Guid TenantId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public Guid? ActiveVersionId { get; private set; }
    public DateTime? PrefixLockedAtUtc { get; private set; }
    public int LastRecordNumber { get; private set; }

    public bool IsPrefixLocked => PrefixLockedAtUtc is not null;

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

    public void Activate(Guid versionId)
    {
        if (versionId == Guid.Empty) throw new ArgumentException("A version id is required.", nameof(versionId));
        ActiveVersionId = versionId;
    }

    public int IssueNextNumber()
    {
        LastRecordNumber = checked(LastRecordNumber + 1);
        return LastRecordNumber;
    }
}
