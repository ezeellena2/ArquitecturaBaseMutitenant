using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Quién respondió un formulario (E14, §3 y T15): un miembro de la organización o un cliente de la bandeja Clientes.</summary>
public enum FormRespondentKind
{
    Member,
    Contact,
}

/// <summary>
/// Una respuesta numerada e inmutable de un formulario (E14, §3, §4 y decisión 23). El número visible (<c>PREFIX-000123</c>) se
/// arma al leer; la baja de la cuenta de un miembro limpia <see cref="RespondentUserId"/> conservando <see cref="RespondentKind"/>.
/// </summary>
public sealed class FormRecord : Entity, ITenantOwned, IVersioned, IGrowsWithoutBound
{
    public const string WhatsAppChannel = "whatsapp";
    public const string WebChannel = "web";

    public static IReadOnlyList<string> Channels { get; } = Array.AsReadOnly<string>([WhatsAppChannel, WebChannel]);

    private const int DisplayDigits = 6;

    private FormRecord() { }

    public Guid TenantId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public Guid VersionId { get; private set; }
    public Guid? RuleSetId { get; private set; }
    public FormRecordState State { get; private set; } = FormRecordState.Received;
    public uint Version { get; private set; }
    public Guid? CorrectionOfRecordId { get; private set; }
    public Guid? SuggestedByRecordId { get; private set; }
    public Guid? SourceDocumentId { get; private set; }
    public string? CorrectionReason { get; private set; }
    public Guid? CorrectedByUserId { get; private set; }
    public DateTime? CorrectedAtUtc { get; private set; }
    public DateTime? SupersededAtUtc { get; private set; }
    public DateTime? VoidedAtUtc { get; private set; }
    public Guid? VoidedByUserId { get; private set; }
    public string? VoidReason { get; private set; }
    public int Number { get; private set; }
    public string SourceKey { get; private set; } = string.Empty;
    public string Channel { get; private set; } = string.Empty;
    public FormRespondentKind RespondentKind { get; private set; }
    public Guid? RespondentUserId { get; private set; }
    public Guid? RespondentContactId { get; private set; }
    /// <summary>Referencia de purga del punto. No modifica quién respondió ni su acceso.</summary>
    public Guid? LocationAccountId { get; private set; }
    public Guid[] RespondentCompanyIds { get; private set; } = [];
    public Guid[] HiddenFieldIds { get; private set; } = [];
    public DateTime SubmittedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static FormRecord CreateMember(Guid definitionId, Guid versionId, int number, string sourceKey, string channel,
        Guid respondentUserId, IEnumerable<Guid> respondentCompanyIds, DateTime submittedAtUtc, DateTime createdAtUtc)
    {
        if (respondentUserId == Guid.Empty) throw new ArgumentException("A member user id is required.", nameof(respondentUserId));
        ArgumentNullException.ThrowIfNull(respondentCompanyIds);
        var companies = respondentCompanyIds.Where(id => id != Guid.Empty).Distinct().Order().ToArray();

        return CreateCore(definitionId, versionId, number, sourceKey, channel, FormRespondentKind.Member,
            respondentUserId, respondentContactId: null, companies, submittedAtUtc, createdAtUtc);
    }

    public static FormRecord CreateContact(Guid definitionId, Guid versionId, int number, string sourceKey, string channel,
        Guid respondentContactId, DateTime submittedAtUtc, DateTime createdAtUtc)
    {
        if (respondentContactId == Guid.Empty) throw new ArgumentException("A contact id is required.", nameof(respondentContactId));

        return CreateCore(definitionId, versionId, number, sourceKey, channel, FormRespondentKind.Contact,
            respondentUserId: null, respondentContactId, [], submittedAtUtc, createdAtUtc);
    }

    public void ForgetRespondent() => RespondentUserId = null;

    public void SealRules(Guid? ruleSetId)
    {
        if (ruleSetId == Guid.Empty) throw new ArgumentException("A rule set id cannot be empty.", nameof(ruleSetId));
        if (RuleSetId is not null) throw new InvalidOperationException("This record already has a rule set.");
        RuleSetId = ruleSetId;
    }

    public void RequestApproval() => State = FormRecordState.PendingApproval;

    public void ResolveApproval(bool approved) => State = approved ? FormRecordState.Approved : FormRecordState.Rejected;

    public void Supersede(DateTime atUtc)
    {
        SupersededAtUtc = atUtc;
        State = FormRecordState.Superseded;
    }

    public FormRecord CreateCorrection(Guid versionId, string sourceKey, string reason, Guid actorId, DateTime atUtc)
    {
        var replacement = CreateCore(DefinitionId, versionId, Number, sourceKey, Channel, RespondentKind,
            RespondentUserId, RespondentContactId, [.. RespondentCompanyIds], SubmittedAtUtc, atUtc);
        replacement.SuggestedByRecordId = SuggestedByRecordId;
        replacement.SourceDocumentId = SourceDocumentId;
        replacement.RecordCorrection(Id, reason, actorId, atUtc);
        return replacement;
    }

    public void SealDocumentSource(Guid documentId)
    {
        if (documentId == Guid.Empty) throw new ArgumentException("A source document is required.", nameof(documentId));
        if (SourceDocumentId is not null) throw new InvalidOperationException("The source document is already sealed.");
        SourceDocumentId = documentId;
    }

    public void SealSuggestionSource(Guid previousRecordId)
    {
        if (previousRecordId == Guid.Empty || previousRecordId == Id) throw new ArgumentException("A distinct source record is required.", nameof(previousRecordId));
        if (SuggestedByRecordId is not null) throw new InvalidOperationException("The suggestion source is already sealed.");
        SuggestedByRecordId = previousRecordId;
    }

    public void RecordCorrection(Guid previousRecordId, string reason, Guid userId, DateTime atUtc)
    {
        CorrectionOfRecordId = previousRecordId;
        CorrectionReason = reason;
        CorrectedByUserId = userId;
        CorrectedAtUtc = atUtc;
    }

    public void Void(Guid userId, string reason, DateTime atUtc)
    {
        VoidedByUserId = userId;
        VoidReason = reason;
        VoidedAtUtc = atUtc;
        State = FormRecordState.Voided;
    }

    public void SetLocationAccount(Guid? userId)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A location account cannot be empty.", nameof(userId));
        LocationAccountId = userId;
    }

    public void SetHiddenFields(IEnumerable<Guid> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        HiddenFieldIds = [.. fields.Distinct().Order()];
    }

    public static string FormatDisplayNumber(string prefix, int number)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return $"{prefix.Trim()}-{FormCatalogValueText.Number(number).PadLeft(DisplayDigits, '0')}";
    }

    private static FormRecord CreateCore(Guid definitionId, Guid versionId, int number, string sourceKey, string channel,
        FormRespondentKind respondentKind, Guid? respondentUserId, Guid? respondentContactId, Guid[] companyIds,
        DateTime submittedAtUtc, DateTime createdAtUtc)
    {
        if (definitionId == Guid.Empty) throw new ArgumentException("A definition id is required.", nameof(definitionId));
        if (versionId == Guid.Empty) throw new ArgumentException("A version id is required.", nameof(versionId));
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        if (sourceKey.Trim().Length > FormsTextLimits.RecordSourceKey)
            throw new ArgumentException("SourceKey exceeds its maximum length.", nameof(sourceKey));
        if (channel.Trim().Length > TextLimits.ShortName)
            throw new ArgumentException("Channel exceeds its maximum length.", nameof(channel));
        if (submittedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(submittedAtUtc));
        if (createdAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(createdAtUtc));

        return new FormRecord
        {
            DefinitionId = definitionId,
            VersionId = versionId,
            Number = number,
            SourceKey = sourceKey.Trim(),
            Channel = channel.Trim(),
            RespondentKind = respondentKind,
            RespondentUserId = respondentUserId,
            RespondentContactId = respondentContactId,
            RespondentCompanyIds = companyIds,
            SubmittedAtUtc = submittedAtUtc,
            CreatedAtUtc = createdAtUtc,
        };
    }
}
