using System.Collections.Frozen;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>A qué tipo de destinatario está dirigido un formulario estructurado.</summary>
public enum StructuredFormAudience
{
    Employees,
    Customers,
    Both,
}

/// <summary>Metadatos de una opción de formulario ofrecible en la configuración del asistente.</summary>
public sealed record StructuredOfferFormOption(Guid Id, string Name, StructuredFormAudience Audience);

/// <summary>El tipo de respuesta que espera una pregunta estructurada.</summary>
public enum StructuredQuestionType
{
    ShortText,
    LongText,
    Number,
    Date,
    YesNo,
    Choice,
    MultiChoice,
    Photo,
    Document,
    Calculation,
    Rows,
    Location,
    Email,
}

/// <summary>Origen permitido para una foto elegida en el canal.</summary>
public enum StructuredPhotoSource
{
    CameraOrGallery,
    CameraOnly,
}

/// <summary>Qué clase de interlocutor recibe o contesta el formulario en el canal.</summary>
public enum StructuredRecipientKind
{
    Member,
    Contact,
}

/// <summary>Qué claves del origen componen el título y el detalle de cada opción dinámica.</summary>
public sealed record StructuredOptionPresentation(IReadOnlyList<string> Title, IReadOnlyList<string> Description);

/// <summary>Una opción fija sellada dentro de una pregunta de selección.</summary>
public sealed record StructuredQuestionChoice(Guid ChoiceId, string Label)
{
    public override string ToString() => nameof(StructuredQuestionChoice);
}

/// <summary>
/// Un filtro de las opciones dinámicas de una pregunta: el campo <see cref="FieldId"/> de cada opción es igual a
/// <see cref="Value"/> (fijo) o, con <see cref="RecipientAttributeId"/>, al valor de ese atributo de quien lo recibe. Los filtros de
/// una pregunta se unen con «y». Lo aplica quien arma las opciones; el canal no los usa.
/// </summary>
public sealed record StructuredOptionFilter(Guid FieldId, Guid? RecipientAttributeId, string? Value, Guid? SourceFieldId = null)
{
    public override string ToString() => nameof(StructuredOptionFilter);
}

/// <summary>Una condición sellada que se aplica antes de mostrar una pregunta.</summary>
public sealed record StructuredFormCondition(Guid FieldId, string Operator, IReadOnlyList<string> Values)
{
    public override string ToString() => nameof(StructuredFormCondition);
}

/// <summary>Los límites de ítems de un bloque en la versión sellada.</summary>
public sealed record StructuredFormRowsRange(int MinRows, int MaxRows);

/// <summary>Una pieza de la fórmula sellada, sin valores de una respuesta.</summary>
public sealed record StructuredFormulaToken(string Kind, decimal? Number, Guid? FieldId, Guid? CatalogFieldId, string? Operator)
{
    public override string ToString() => nameof(StructuredFormulaToken);
}

/// <summary>La fórmula de una pregunta calculada, sin datos particulares de quien responde.</summary>
public sealed record StructuredFormCalculation(IReadOnlyList<StructuredFormulaToken> Tokens, string? Currency, int Decimals)
{
    public override string ToString() => nameof(StructuredFormCalculation);
}

/// <summary>Una pregunta sellada dentro de una versión estructurada; <see cref="Filters"/> filtran sus opciones dinámicas.</summary>
public sealed record StructuredFormQuestion(
    Guid FieldId,
    StructuredQuestionType Type,
    string Label,
    string? Help,
    bool Required,
    int? MaxLength,
    int? Decimals,
    int? MinSelections,
    int? MaxSelections,
    Guid? CatalogId,
    StructuredOptionPresentation? Presentation,
    IReadOnlyList<StructuredQuestionChoice> Options,
    IReadOnlyList<StructuredOptionFilter>? Filters = null,
    StructuredPhotoSource? PhotoSource = null,
    int? MinFiles = null,
    int? MaxFiles = null,
    IReadOnlyList<StructuredFormCondition>? VisibleIf = null,
    StructuredFormRowsRange? Rows = null,
    Guid? RowsOf = null,
    StructuredFormCalculation? Calculation = null)
{
    public override string ToString() => nameof(StructuredFormQuestion);
}

/// <summary>Un título de sección sellado; <see cref="Start"/> indica cuántas preguntas van antes.</summary>
public sealed record StructuredSectionTitle(Guid TitleId, string Text, int Start)
{
    public override string ToString() => nameof(StructuredSectionTitle);
}

/// <summary>La forma sellada de una versión que un canal comprueba, publica o envía.</summary>
public sealed record StructuredFormVersion(
    Guid DefinitionId,
    Guid VersionId,
    int Number,
    string Prefix,
    string Name,
    StructuredFormAudience Audience,
    string SubmitLabel,
    IReadOnlyList<StructuredFormQuestion> Questions,
    IReadOnlyList<StructuredSectionTitle> Titles,
    string ContentHash,
    int? MaxFileBytes = null,
    bool AppOnly = false,
    bool PublishedWithoutNumber = false)
{
    public bool ReadsDocuments { get; init; }
    public Guid? DocumentAttachmentFieldId { get; init; }
    public IReadOnlyDictionary<Guid, string> ChatPrefillFields { get; init; } = FrozenDictionary<Guid, string>.Empty;

    public override string ToString() => nameof(StructuredFormVersion);
}

/// <summary>La persona destinataria o autora en el canal: un miembro de la organización o un contacto externo.</summary>
public sealed record StructuredRecipient(StructuredRecipientKind Kind, Guid? UserId, Guid? ContactId)
{
    public static StructuredRecipient Member(Guid userId)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A user id is required.", nameof(userId));
        return new(StructuredRecipientKind.Member, userId, null);
    }

    public static StructuredRecipient Contact(Guid contactId)
    {
        if (contactId == Guid.Empty) throw new ArgumentException("A contact id is required.", nameof(contactId));
        return new(StructuredRecipientKind.Contact, null, contactId);
    }
}

/// <summary>La referencia al catálogo y al elemento ofrecido en una pregunta dinámica.</summary>
public sealed record StructuredCatalogItemRef(Guid CatalogId, Guid ItemId);

/// <summary>
/// Una opción dinámica resuelta para este envío; <see cref="Value"/> lleva el valor tipado canónico cuando el origen es numérico o de fecha.
/// </summary>
public sealed record StructuredOfferedOption(
    StructuredCatalogItemRef ItemRef,
    string Text,
    string? Detail = null,
    string? Code = null,
    string? Value = null)
{
    public override string ToString() => nameof(StructuredOfferedOption);
}

/// <summary>La cantidad de opciones resueltas en una pregunta dinámica, sin exponer sus textos al operador.</summary>
public sealed record StructuredOptionCount(Guid FieldId, string Label, int Count)
{
    public override string ToString() => nameof(StructuredOptionCount);
}

/// <summary>
/// Un impedimento de la oferta dinámica para enviar esta versión al destinatario: <see cref="MinSelections"/> va con
/// <c>TooFewOptions</c> y <see cref="MaxOptions"/>, el tope de la pregunta (200 o 20), con <c>TooManyOptions</c>.
/// <see cref="DataName"/> es el nombre del dato que le falta al destinatario, con <c>RecipientDataMissing</c>.
/// </summary>
public sealed record StructuredOfferProblem(Guid? FieldId, string? Label, string Code, int? MinSelections = null, int? MaxOptions = null,
    string? DataName = null)
{
    /// <summary>La clave de <see cref="DataName"/> en el error del canal al mandar, la misma que lee la pantalla (<c>dataName</c>).</summary>
    public const string DataNameKey = "dataName";

    public override string ToString() => nameof(StructuredOfferProblem);
}

/// <summary>Una versión publicada listada para elegir qué enviar en una conversación.</summary>
public sealed record StructuredFormChoice(
    Guid DefinitionId,
    Guid VersionId,
    int VersionNumber,
    string Name,
    string Prefix,
    int QuestionCount,
    IReadOnlyList<StructuredOptionCount> OptionCounts,
    IReadOnlyList<StructuredOfferProblem> OfferProblems,
    bool AppOnly = false,
    bool PublishedWithoutNumber = false)
{
    public override string ToString() => nameof(StructuredFormChoice);
}

/// <summary>La versión publicada junto con la oferta dinámica resuelta para el destinatario.</summary>
public sealed record StructuredSendableForm(
    StructuredFormVersion Version,
    IReadOnlyDictionary<Guid, IReadOnlyList<StructuredOfferedOption>> Offers,
    IReadOnlyList<StructuredOfferProblem> Problems)
{
    public string? OfferWhen { get; init; }
    internal string? Icon { get; init; }

    public override string ToString() => nameof(StructuredSendableForm);
}
