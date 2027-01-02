using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Los datos persistidos de un formulario para armar <see cref="FormDetailResponse"/> sin exponer entidades de EF en Application. De
/// la fila de estado (E17): la baja, quién la hizo y la numeración, que es la cantidad de respuestas.
/// </summary>
public sealed record FormStoredDetailRow(Guid Id, string Name, string Prefix, bool PrefixLocked, FormAudience Audience,
    string DraftJson, FormStoredActiveVersionRow? ActiveVersion, FormStoredPublicationRow? Publication, DateTime ModifiedAtUtc,
    Guid? ModifiedBy, uint Version, DateTime? DeactivatedAtUtc, Guid? DeactivatedByUserId, int LastRecordNumber)
{
    public string? Icon { get; init; }

    public Guid? SourceTemplateId { get; init; }
    public int? SourceTemplateVersion { get; init; }
    public string? OfferWhen { get; init; }
    public bool? AutoLoad { get; init; }

    /// <summary>Si tiene respuestas (<c>LastRecordNumber &gt; 0</c>): las respuestas no se borran.</summary>
    public bool HasRecords => LastRecordNumber > 0;

    public override string ToString() => nameof(FormStoredDetailRow);
}

/// <summary>La versión activa persistida de un formulario.</summary>
public sealed record FormStoredActiveVersionRow(Guid Id, int Number, DateTime PublishedAtUtc, bool AppOnly = false)
{
    public FormAudience Audience { get; init; }
    public bool PublishedWithoutNumber { get; init; }
}

/// <summary>La última publicación persistida de un formulario.</summary>
public sealed record FormStoredPublicationRow(Guid Id, FormPublicationState State, int VersionNumber, string? FlowName,
    string? ErrorCode, string? IssuesJson, Guid RequestedByUserId)
{
    public override string ToString() => nameof(FormStoredPublicationRow);
}

/// <summary>Instantánea de una versión sellada para comparar cambios del borrador y comprobar cuentas sin el Flow (E14, B5).</summary>
public sealed record FormStoredVersionSnapshotRow(Guid Id, int Number, string QuestionsJson, string? TitlesJson, string ContentHash,
    bool AppOnly = false)
{
    public override string ToString() => nameof(FormStoredVersionSnapshotRow);
}

/// <summary>
/// Los datos persistidos que necesita <c>publication-checks</c> sin abrir transacción (E14, §6.3). <see cref="IsDeactivated"/> y
/// <see cref="LastRecordNumber"/> salen de la fila de estado: sobre uno dado de baja publicar es reactivar, y la próxima respuesta
/// sigue la numeración (E17).
/// </summary>
public sealed record FormPublicationCheckContextRow(Guid Id, string Name, string Prefix, string DraftJson, int LastVersionNumber,
    Guid? OpenPublicationId, FormStoredVersionSnapshotRow? ActiveVersion, bool IsDeactivated, int LastRecordNumber)
{
    public override string ToString() => nameof(FormPublicationCheckContextRow);
}

/// <summary>
/// Lo que dice si una versión sellada todavía se usa (E17, B7): la versión activa y la baja de su formulario, si se borró y si tiene
/// una publicación abierta. Lo lee el canal, para retirar los Flows de las que ya no se usan.
/// </summary>
public sealed record FormVersionUsageRow(Guid VersionId, Guid? ActiveVersionId, DateTime? DeactivatedAtUtc, bool IsDeleted,
    bool HasOpenPublication)
{
    public override string ToString() => nameof(FormVersionUsageRow);
}

/// <summary>Una versión sellada y su formulario (E17, B12): lo que el canal dice de cada versión se suma por formulario.</summary>
public sealed record FormVersionOfFormRow(Guid FormId, Guid VersionId);

/// <summary>Una publicación fallida para avisar en la campana a quien tiene <c>forms.publish</c> (E14, B5).</summary>
public sealed record FormFailedPublicationRow(Guid PublicationId, Guid FormId, string FormName, int VersionNumber, DateTime FailedAtUtc)
{
    public override string ToString() => nameof(FormFailedPublicationRow);
}

/// <summary>Versión sellada cuya publicación terminó en <see cref="FormPublicationState.Published"/> (E14, B7 y B8).</summary>
public sealed record FormStoredPublishedVersionRow(
    Guid DefinitionId,
    Guid VersionId,
    int Number,
    string Prefix,
    string Name,
    FormAudience Audience,
    string SubmitLabel,
    string QuestionsJson,
    string? TitlesJson,
    string ContentHash,
    int? MaxFileBytes = null,
    bool AppOnly = false,
    bool PublishedWithoutNumber = false)
{
    public string? OfferWhen { get; init; }
    public DateTime? DeactivatedAtUtc { get; init; }
    public string? ReadingJson { get; init; }
    public string? Icon { get; init; }
    public override string ToString() => nameof(FormStoredPublishedVersionRow);
}

public sealed record FormOfferCandidateCursor(string Name, Guid DefinitionId);

public sealed record FormOfferOptionRow(Guid Id, string Name, FormAudience Audience);
