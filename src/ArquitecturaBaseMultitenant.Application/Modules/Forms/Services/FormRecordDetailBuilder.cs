using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma el detalle de una respuesta (E15, B7, 266 y 267): la fila de la planilla y la forma de la versión con que se cargó, no la de
/// la activa (su nombre, sus preguntas en orden, cada una de catálogo con los datos de sus subcolumnas, y sus títulos). Si llegó por un
/// formulario mandado desde una conversación, suma quién lo mandó, con su nombre leído en el mismo pedido que el de quien cargó, y
/// cuándo; la conversación y su bandeja, solo si el módulo dice que quien mira puede atenderla (<see cref="IStructuredRecordOriginSource"/>).
/// Forms no sabe de WhatsApp: sin el módulo no hay origen.
/// </summary>
internal sealed class FormRecordDetailBuilder(FormRecordRowBuilder rows, IStructuredRecordOriginSource origins,
    FormRecordMutationGuard mutation, IFormDocumentReviewReader documents, IStructuredInboxAccess inboxes)
{
    // Los nombres de conversationInbox, los mismos de ?inbox= en la bandeja de WhatsApp.
    private const string Customers = "customers";
    private const string Internal = "internal";

    public async Task<FormRecordDetailResponse> BuildAsync(FormRecordSchema schema, FormRecordDetailRow detail, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(detail);
        var isWeb = detail.Record.Channel == FormRecord.WebChannel;
        var origin = isWeb ? null : await origins.FindAsync(detail.SourceKey, ct);
        var document = schema.OwnRespondentUserId is null && detail.SourceDocumentId is { } documentId
            ? await documents.FindAsync(documentId, ct) : null;
        if (document is not null && !await inboxes.CanAttendAsync(document.SourceInbox, ct)) document = null;
        var (row, names) = await rows.BuildOneAsync(schema, detail.Record, detail.Values, detail.Files,
            [origin?.SentByUserId, detail.CorrectedByUserId, detail.VoidedByUserId, detail.PreviousApproval?.UserId, document?.ReviewedByUserId],
            detail.ItemValues, ct);
        var canChange = await mutation.CanChangeAsync(detail.Record.RespondentUserId, detail.Record.State,
            schema.OwnRespondentUserId is not null, ct);
        var version = schema.VersionsById[detail.Record.VersionId];
        return new FormRecordDetailResponse(
            row.Id,
            row.DisplayNumber,
            row.VersionNumber,
            row.SubmittedAtUtc,
            row.Channel,
            row.Respondent,
            row.Companies,
            version.Name,
            [.. version.Questions.Select(question => ToQuestion(schema, question))],
            FormDraftEditor.ToTitleResponses(FormDraft.TitlesFromJson(detail.TitlesJson)),
            row.Values,
            origin is null ? null : new FormRecordSentByResponse(Name(names, origin.SentByUserId), origin.SentAtUtc) { ByAssistant = origin.ByAssistant, AssistantName = origin.AssistantName },
            origin?.ConversationId,
            origin?.ConversationInbox switch
            {
                StructuredConversationInbox.Customers => Customers,
                StructuredConversationInbox.Internal => Internal,
                _ => null,
            })
        {
            EnteredBy = isWeb ? new FormRecordEnteredByResponse(row.Respondent.Name, row.SubmittedAtUtc) : null,
            LocationRequested = origin?.LocationRequested,
            LocationReceived = origin?.LocationReceived,
            LocationSkipped = origin?.LocationSkipped,
            State = row.State,
            Corrected = row.Corrected,
            HasPdf = row.HasPdf,
            SupersededBy = detail.SupersededBy,
            PreviousRevisionId = detail.PreviousRevisionId,
            PreviousApproval = detail.PreviousApproval is { } previous
                ? new FormPreviousApprovalResponse(schema.OwnRespondentUserId is null ? ActorName(names, previous.UserId) : null, previous.AtUtc)
                : null,
            PreviousHasPdf = detail.PreviousHasPdf,
            CorrectionReason = detail.CorrectionReason,
            Version = detail.Version,
            CanCorrect = canChange,
            CanVoid = canChange,
            CorrectedBy = detail.CorrectedAtUtc is { } correctedAt
                ? new FormWorkflowActorResponse(ActorName(names, detail.CorrectedByUserId), correctedAt) : null,
            Voided = detail.VoidedAtUtc is { } voidedAt && detail.VoidReason is { } reason
                ? new FormRecordVoidedResponse(ActorName(names, detail.VoidedByUserId), voidedAt, reason) : null,
            Rejection = detail.Rejection,
            Chain = detail.Chain,
            SourceDocument = document is null ? null : new(document.Id, document.FileName, Name(names, document.ReviewedByUserId))
            {
                AutoLoadedAtUtc = document.AutoLoadedAtUtc,
            },
            Origin = schema.OwnRespondentUserId is null && origin?.Proposed is { Count: > 0 } proposed
                ? DescribeProposed(proposed, version.Questions, detail.OriginalValues ?? detail.Values) : null,
        };
    }

    private static FormRecordAssistantOriginResponse DescribeProposed(IReadOnlyList<StructuredProposedValue> proposed,
        IReadOnlyList<FormDraftQuestion> questions, IReadOnlyList<FormRecordValueRow> submitted)
    {
        var types = questions.ToDictionary(question => question.FieldId, question => question.Type);
        var answers = submitted.ToLookup(value => value.FieldId);
        var compared = new List<FormRecordProposedValueResponse>();
        foreach (var proposedValue in proposed)
        {
            if (!types.TryGetValue(proposedValue.FieldId, out var type) || ProjectValue(type, proposedValue) is not { } value) continue;
            compared.Add(new(proposedValue.FieldId, value, !SameValue(value, answers[proposedValue.FieldId].FirstOrDefault())));
        }
        return new FormRecordAssistantOriginResponse(compared);
    }

    private static FormRecordValueResponse? ProjectValue(FormQuestionType type, StructuredProposedValue proposed) => type switch
    {
        FormQuestionType.ShortText or FormQuestionType.LongText => new FormRecordTextValueResponse(proposed.Value),
        FormQuestionType.Number => new FormRecordNumberValueResponse(proposed.Value),
        FormQuestionType.Date when DateOnly.TryParseExact(proposed.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date) => new FormRecordDateValueResponse(date),
        FormQuestionType.YesNo when bool.TryParse(proposed.Value, out var yesNo) => new FormRecordBoolValueResponse(yesNo),
        FormQuestionType.Choice when proposed.ItemId is { } id => new FormRecordChoicesValueResponse([new(id, proposed.Value, null, null, null, null, [])]),
        _ => null,
    };

    private static bool SameValue(FormRecordValueResponse proposed, FormRecordValueRow? submitted) => (proposed, submitted) switch
    {
        (FormRecordChoicesValueResponse prior, { ChoiceId: { } current }) => prior.Choices[0].Id == current,
        (FormRecordNumberValueResponse prior, { NumberValue: { } current }) => decimal.TryParse(prior.Number, NumberStyles.Number,
            CultureInfo.InvariantCulture, out var initial) && initial == current,
        (FormRecordTextValueResponse prior, { TextValue: { } current }) => string.Equals(prior.Text, current, StringComparison.Ordinal),
        (FormRecordDateValueResponse prior, { DateValue: { } current }) => prior.Date == current,
        (FormRecordBoolValueResponse prior, { BoolValue: { } current }) => prior.Bool == current,
        _ => false,
    };

    private static string ActorName(FormRecordRespondentNames names, Guid? userId) =>
        Name(names, userId) ?? FormsTexts.Get("RecordExport.Respondent.Unknown");

    private static string? Name(FormRecordRespondentNames names, Guid? userId) =>
        userId is { } id ? names.Accounts.GetValueOrDefault(id) : null;

    // Una pregunta de catálogo lleva los datos de sus subcolumnas de la planilla, en su orden; las demás, ninguno.
    private static FormRecordVersionQuestionResponse ToQuestion(FormRecordSchema schema, FormDraftQuestion question) => new(
        question.FieldId,
        question.Type,
        question.Label,
        question.MaxLength,
        FormRecordColumnsBuilder.DecimalsOf(question),
        question.CatalogId is null || !schema.QuestionsById.TryGetValue(question.FieldId, out var unified)
            ? null
            : [.. unified.Subcolumns.Select(field => new FormRecordCatalogFieldResponse(field.CatalogFieldId, field.Key, field.Name))])
    {
        Calculation = FormLogicPolicy.DescribeCalculation(question.Calculation),
        RowsOf = question.RowsOf,
    };
}
