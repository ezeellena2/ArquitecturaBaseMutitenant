using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Valida la respuesta recibida contra la versión sellada, comprueba idempotencia por <c>SourceKey</c>, revalida membresía, permiso y
/// audiencia, bloquea catálogos a mano y sus fuentes para verificar vigencia de opciones y sellar <c>ChoiceFields</c> con lectura en lote
/// de opciones fuente (sin N+1), y persiste <see cref="FormRecord"/> y <see cref="FormRecordValue"/> dentro de la UoW del servicio
/// (E14, §6.7, §6b.3, T20 y T22).
/// </summary>
internal sealed partial class FormRecordWriter(
    IFormRecordRepository records,
    IFormCatalogRepository catalogs,
    IFormCatalogReader catalogReader,
    FormRecordNumberIssuer numberIssuer,
    FormRecordRespondentGuard respondents,
    FormOfferBuilder offers,
    FormActionPlanBuilder actions,
    FormDocumentCaptureWriter sourceDocuments)
{
    public async Task<Result<FormRecordWriteOutcome>> WriteAsync(
        FormRecordWriteRequest request,
        DateTime nowUtc,
        CancellationToken ct)
    {
        var capture = request.Capture;
        var isWeb = request.Channel == FormRecord.WebChannel;
        if (request.WebKey is { } key)
        {
            var scoped = ScopeWebCapture(capture, key, nowUtc);
            if (scoped.IsFailure) return scoped.Error;
            capture = scoped.Value;
        }

        if (string.IsNullOrWhiteSpace(capture.SourceKey) || capture.VersionId == Guid.Empty)
        {
            return FormRecordErrors.InvalidResponse;
        }

        if (await records.GetBySourceKeyAsync(capture.SourceKey, ct) is { } existing)
        {
            return await ReadExistingRecordAsync(existing, isWeb ? capture : null, ct);
        }

        var version = await records.GetVersionAsync(capture.VersionId, ct);
        if (version is null)
        {
            return FormRecordErrors.InvalidResponse;
        }

        if (capture.DefinitionId != Guid.Empty && version.DefinitionId != capture.DefinitionId)
        {
            return FormRecordErrors.InvalidResponse;
        }

        // La versión existe pero el formulario no: se borró con este envío abierto (E17, B2). Uno dado de baja sí llega y se guarda.
        var definition = await records.GetDefinitionAsync(version.DefinitionId, ct);
        if (definition is null)
        {
            return FormDefinitionErrors.NotFound;
        }

        var respondentCheck = await respondents.RevalidateAsync(capture.Respondent, isWeb ? FormAudience.Employees : version.Audience, ct);
        if (respondentCheck.IsFailure)
        {
            return respondentCheck.Error;
        }

        if (capture.SuggestedByRecordId is { } suggestionSource && (isWeb || !await IsSuggestionSourceAsync(capture, suggestionSource, version.DefinitionId, ct)))
            return FormRecordErrors.InvalidResponse;

        if (isWeb && capture.SourceDocumentId is not null) return FormRecordErrors.InvalidResponse;
        var humanReview = request.ReviewedDocument;
        var preparedDocument = humanReview?.Source ?? request.AutomaticDocument;
        var source = Result.Success<FormDocumentCaptureSource?>(preparedDocument);
        if (preparedDocument is null && capture.SourceDocumentId is not null)
            source = await sourceDocuments.ReadAsync(capture, version, nowUtc, ct);
        if (source.IsFailure) return source.Error;
        var validationChannel = preparedDocument is null ? request.Channel : FormRecord.WebChannel;

        var questions = version.ReadQuestions();
        Guid[] retainedFields = source.Value?.Attachment is { } retained ? [retained.FieldId] : [];
        var plan = FormRecordLogicPolicy.Prepare(questions, capture, validationChannel, retainedFields);
        if (plan.IsFailure) return plan.Error;

        // El estado del formulario antes que los catálogos, en el mismo orden que publicar y guardar el borrador: si no, una
        // respuesta y una publicación nueva que usan el mismo catálogo se traban entre sí.
        if (await records.LockStateAsync(definition.Id, ct) is not { } state)
        {
            return FormRecordErrors.InvalidResponse;
        }

        // Borrar toma la misma fila: uno que la tuvo antes que esta respuesta recién se ve acá, así no se numera una respuesta suya.
        if (await records.GetDefinitionAsync(definition.Id, ct) is null)
        {
            return FormDefinitionErrors.NotFound;
        }

        if (isWeb && CheckWebVersion(state, version) is { } unavailable) return unavailable;

        var prepared = await PrepareValuesAsync(plan.Value, questions, capture, validationChannel, [], null, ct);
        if (prepared.IsFailure) return prepared.Error;
        if (source.Value is not null)
        {
            var verified = await sourceDocuments.ValidateBanksAsync(version, prepared.Value.Capture, validationChannel, ct);
            if (verified.IsFailure) return verified.Error;
        }

        var numberResult = await numberIssuer.IssueNextAsync(definition.Id, ct);
        if (numberResult.IsFailure)
        {
            return numberResult.Error;
        }

        var submittedAtUtc = capture.SubmittedAtUtc.Kind == DateTimeKind.Utc
            ? capture.SubmittedAtUtc
            : DateTime.SpecifyKind(capture.SubmittedAtUtc, DateTimeKind.Utc);
        var record = capture.Respondent.Kind == StructuredRecipientKind.Member
            ? FormRecord.CreateMember(
                definition.Id,
                version.Id,
                numberResult.Value,
                capture.SourceKey,
                request.Channel,
                capture.Respondent.UserId!.Value,
                respondentCheck.Value,
                submittedAtUtc,
                nowUtc)
            : FormRecord.CreateContact(
                definition.Id,
                version.Id,
                numberResult.Value,
                capture.SourceKey,
                request.Channel,
                capture.Respondent.ContactId!.Value,
                submittedAtUtc,
                nowUtc);

        if (capture.SuggestedByRecordId is { } previous) record.SealSuggestionSource(previous);
        if (source.Value is { } document)
        {
            record.SealDocumentSource(document.Document.Id);
            if (request.AutomaticDocument is not null)
            {
                var loaded = document.Document.MarkAutoLoaded(record.Id, nowUtc, document.Signature);
                if (loaded.IsFailure) return loaded.Error;
            }
            else if (humanReview is null) document.Document.ConfirmFromFlow(record.Id, nowUtc, document.Signature, document.ProposedExpiryDays);
            else
            {
                var confirmed = document.Document.MarkConfirmed(record.Id, humanReview.Reviewer, nowUtc,
                    humanReview.Signature, humanReview.DuplicateOfId);
                if (confirmed.IsFailure) return confirmed.Error;
            }
        }

        var written = await PersistAsync(record, definition, version, state, prepared.Value, nowUtc, ct);
        return written with { RetainedDocument = source.Value?.Attachment };
    }

    private async Task<bool> IsSuggestionSourceAsync(StructuredRecordCapture capture, Guid sourceId, Guid definitionId, CancellationToken ct) =>
        sourceId != Guid.Empty && await records.FindAsync(sourceId, ct) is { Channel: FormRecord.WhatsAppChannel } source
        && source.DefinitionId != definitionId && source.RespondentUserId == capture.Respondent.UserId
        && source.RespondentContactId == capture.Respondent.ContactId
        && source.RespondentKind == (capture.Respondent.Kind == StructuredRecipientKind.Member ? FormRespondentKind.Member : FormRespondentKind.Contact);

    private async Task<Result<FormRecordPreparedWrite>> PrepareValuesAsync(FormRecordCapturePlan plan,
        IReadOnlyList<FormDraftQuestion> questions, StructuredRecordCapture capture, string channel,
        IReadOnlyCollection<Guid> mutationAccounts, IReadOnlyDictionary<(Guid FieldId, Guid ChoiceId), string>? keptChoiceFields,
        CancellationToken ct)
    {
        var isWeb = channel == FormRecord.WebChannel;
        var byField = plan.ValuesByField();
        var catalogContext = await LockAndLoadCatalogContextAsync(isWeb ? [.. plan.Questions, .. plan.RowQuestions] : questions, byField, isWeb, ct);
        if (keptChoiceFields is not null) catalogContext = catalogContext with { KeptChoiceFields = keptChoiceFields };
        if (isWeb)
        {
            var eligible = await offers.ResolveEntrySelectionsAsync(plan, capture.Respondent, catalogContext, ct);
            if (eligible.IsFailure) return eligible.Error;
            byField = plan.ValuesByField();
        }
        var prepared = FormRecordLogicPolicy.Seal(plan, catalogContext, channel);
        if (prepared.IsFailure) return prepared.Error;

        var locationAccountId = plan.Values.Values.Any(value => value.Location is not null)
            ? capture.LocationAccountId ?? capture.Respondent.UserId
            : null;
        var redacted = await respondents.LockCapturePrivacyAsync(plan.RowQuestions, byField, catalogContext.Catalogs,
            locationAccountId, ct, mutationAccounts);
        return redacted.IsSuccess ? new FormRecordPreparedWrite(prepared.Value, redacted.Value, locationAccountId) : redacted.Error;
    }

    internal async Task<FormRecordWriteOutcome> PersistAsync(FormRecord record, FormDefinition definition, FormVersion version,
        FormDefinitionState state, FormRecordPreparedWrite prepared, DateTime nowUtc, CancellationToken ct)
    {
        var plan = prepared.Capture.Plan;
        record.SetHiddenFields(plan.HiddenFields);
        record.SetLocationAccount(prepared.LocationAccountId);
        var (entities, items) = FormRecordLogicPolicy.Materialize(record.Id, prepared.Capture, prepared.RedactedChoices);
        records.Add(record);
        records.AddValues(entities);
        records.AddRowValues(items);
        var catalogFieldRows = prepared.Capture.CatalogFields()
            .OrderBy(entry => entry.Key.FieldId)
            .ThenBy(entry => entry.Key.CatalogFieldId)
            .Select(entry => FormRecordCatalogField.Create(
                definition.Id,
                entry.Key.FieldId,
                entry.Value.Id,
                entry.Value.Key,
                entry.Value.Name,
                entry.Value.Type,
                entry.Value.Position))
            .ToArray();
        if (catalogFieldRows.Length > 0)
        {
            await records.AddCatalogFieldsAsync(catalogFieldRows, ct);
        }

        if (state.ActiveRuleSetId is { } ruleSetId)
            await actions.SealReceivedAsync(record, ruleSetId, nowUtc, ct);

        return new FormRecordWriteOutcome(FormStoredRecordSnapshotRow.From(record, definition, version, entities, items),
            plan.Questions, version.ReadMaxFileBytes());
    }

    private static Result<StructuredRecordCapture> ScopeWebCapture(StructuredRecordCapture capture, Guid key, DateTime nowUtc)
    {
        if (key == Guid.Empty || capture.DefinitionId == Guid.Empty) return FormRecordErrors.InvalidResponse;
        if (capture.Respondent.Kind != StructuredRecipientKind.Member || capture.Respondent.UserId is not { } userId || userId == Guid.Empty)
            return FormRecordErrors.NotAllowed;

        // La reserva durable tiene alcance por persona. La clave histórica es única por organización.
        return capture with { SourceKey = $"{FormRecord.WebChannel}:{userId:N}:{key:N}", SubmittedAtUtc = StoredInstant.Truncate(nowUtc) };
    }

    private static Error? CheckWebVersion(FormDefinitionState state, FormVersion version)
    {
        if (!FormAvailabilityPolicy.IsAvailable(state))
            return state.IsDeactivated ? FormEntryErrors.Deactivated : FormDefinitionErrors.NotPublished;
        if (state.ActiveVersionId != version.Id) return FormEntryErrors.VersionChanged;
        return version.Audience == FormAudience.Customers ? FormEntryErrors.NotForEmployees : null;
    }

    internal static bool MatchesExistingSnapshot(FormStoredRecordSnapshotRow snapshot, StructuredRecordCapture capture)
    {
        if (snapshot.VersionId != capture.VersionId) return false;
        if (snapshot.SuggestedByRecordId != capture.SuggestedByRecordId || snapshot.SourceDocumentId != capture.SourceDocumentId) return false;
        if (capture.DefinitionId != Guid.Empty && snapshot.DefinitionId != capture.DefinitionId) return false;

        var expectedKind = capture.Respondent.Kind == StructuredRecipientKind.Member
            ? FormRespondentKind.Member
            : FormRespondentKind.Contact;
        if (snapshot.RespondentKind != expectedKind) return false;
        if (expectedKind == FormRespondentKind.Member && snapshot.RespondentUserId is not null && snapshot.RespondentUserId != capture.Respondent.UserId)
            return false;
        if (expectedKind == FormRespondentKind.Contact && snapshot.RespondentContactId != capture.Respondent.ContactId)
            return false;

        var hidden = snapshot.HiddenFieldIds.ToHashSet();
        if (!capture.InvalidFieldIds.IsSubsetOf(hidden) || capture.Values.Any(value => value is null)) return false;
        return MatchesValues(snapshot.Values, capture.Values.Where(value => !hidden.Contains(value.FieldId))) &&
            MatchesItems(snapshot, capture.Rows);
    }

    private static bool MatchesItems(FormStoredRecordSnapshotRow snapshot, StructuredCapturedRows? incoming)
    {
        var stored = snapshot.Values.SingleOrDefault(value => value.Type == FormQuestionType.Rows);
        if (incoming is null) return stored is null;
        if (incoming.Items is null) return false;
        if (stored is null)
            return incoming.Items.Count == 0 && FormDraft.QuestionsFromJson(snapshot.QuestionsJson)
                .Any(question => question.Type == FormQuestionType.Rows && question.FieldId == incoming.BlockFieldId);
        if (stored.FieldId != incoming.BlockFieldId || stored.NumberValue != incoming.Items.Count) return false;

        var byPosition = snapshot.ItemValues.ToLookup(row => (int)row.RowPosition, row => row.Value);
        for (var position = 0; position < incoming.Items.Count; position++)
        {
            var item = incoming.Items[position];
            if (item is null || item.Any(value => value is null) || !MatchesValues(byPosition[position], item)) return false;
        }

        return true;
    }

    private static bool MatchesValues(IEnumerable<FormStoredRecordValueRow> stored, IEnumerable<StructuredCapturedValue> captured)
    {
        var storedByField = stored.Where(value => value.Type is not (FormQuestionType.Rows or FormQuestionType.Calculation))
            .GroupBy(v => v.FieldId)
            .ToDictionary(g => g.Key, g => g.OrderBy(v => v.Position).ToArray());

        var capturedNonEmpty = captured
            .Where(v => v.Text is not null || v.Number is not null || v.Date is not null || v.Bool is not null
                || v.Choices is { Count: > 0 } || v.Location is not null || v.Email is not null)
            .ToArray();

        if (storedByField.Count != capturedNonEmpty.Length) return false;

        foreach (var incoming in capturedNonEmpty)
        {
            if (!storedByField.Remove(incoming.FieldId, out var storedRows)) return false;
            if (!MatchesFieldRows(storedRows, incoming)) return false;
        }

        return true;
    }

    private static bool MatchesFieldRows(FormStoredRecordValueRow[] storedRows, StructuredCapturedValue incoming)
    {
        if (incoming.Location is { } point)
            return StructuredRecordLocation.Create(point.Latitude, point.Longitude, point.AccuracyMeters) is { } rounded
                && storedRows.Length == (rounded.AccuracyMeters.HasValue ? 3 : 2)
                && storedRows[0].Type == FormQuestionType.Location
                && storedRows[0].NumberValue == rounded.Latitude && storedRows[1].NumberValue == rounded.Longitude
                && (storedRows.Length == 2 || storedRows[2].NumberValue == rounded.AccuracyMeters);

        if (incoming.Choices is { Count: > 0 } choices)
        {
            if (storedRows.Length != choices.Count) return false;
            for (var i = 0; i < choices.Count; i++)
            {
                if (storedRows[i].ChoiceId != choices[i].ChoiceId) return false;
            }
            return true;
        }

        if (storedRows.Length != 1) return false;
        var row = storedRows[0];
        if (incoming.Email is { } email) return row.Type == FormQuestionType.Email && row.TextValue == email.Value;
        if (incoming.Text is not null) return string.Equals(row.TextValue, incoming.Text, StringComparison.Ordinal);
        if (incoming.Number is not null) return row.NumberValue == incoming.Number;
        if (incoming.Date is not null) return row.DateValue == incoming.Date;
        if (incoming.Bool is not null) return row.BoolValue == incoming.Bool;
        return false;
    }

    private async Task<Result<FormRecordWriteOutcome>> ReadExistingRecordAsync(
        FormRecord existing,
        StructuredRecordCapture? webCapture,
        CancellationToken ct)
    {
        if (webCapture is not null)
        {
            if (existing.Channel != FormRecord.WebChannel || existing.RespondentUserId != webCapture.Respondent.UserId
                || existing.DefinitionId != webCapture.DefinitionId || existing.VersionId != webCapture.VersionId)
                return FormRecordErrors.ReplayConflict;

            var respondent = await respondents.RevalidateAsync(webCapture.Respondent, FormAudience.Employees, ct);
            if (respondent.IsFailure) return respondent.Error;
        }

        var version = await records.GetVersionAsync(existing.VersionId, ct);
        var definition = await records.GetDefinitionAsync(existing.DefinitionId, ct);
        if (version is null || definition is null) return FormRecordErrors.InvalidResponse;

        var values = await records.ListValuesByRecordIdAsync(existing.Id, ct);
        var items = values.Any(value => value.Type == FormQuestionType.Rows)
            ? await records.ListRowValuesByRecordIdAsync(existing.Id, ct) : [];
        var snapshot = FormStoredRecordSnapshotRow.From(existing, definition, version, values, items);

        if (webCapture is not null && !MatchesExistingSnapshot(snapshot, webCapture)) return FormRecordErrors.ReplayConflict;

        return new FormRecordWriteOutcome(snapshot);
    }

    private async Task<FormRecordCatalogContext> LockAndLoadCatalogContextAsync(
        IReadOnlyList<FormDraftQuestion> questions,
        ILookup<Guid, StructuredCapturedValue> byFieldId, bool isWeb,
        CancellationToken ct)
    {
        var referencedCatalogIds = questions
            .Where(q => q.CatalogId is not null && (isWeb || byFieldId[q.FieldId].Any(value => value.Choices is { Count: > 0 })))
            .Select(q => q.CatalogId!.Value)
            .Distinct()
            .ToArray();

        if (referencedCatalogIds.Length == 0)
        {
            return FormRecordCatalogContext.Empty;
        }

        await catalogs.LockAllWithSourcesAsync(referencedCatalogIds, ct);
        var loadedCatalogs = (await catalogs.ListByIdsAsync(referencedCatalogIds, ct))
            .ToDictionary(c => c.Id);

        var manualCatalogIds = loadedCatalogs.Values
            .Where(c => c.Source == FormCatalogSource.Manual)
            .Select(c => c.Id)
            .ToArray();

        if (manualCatalogIds.Length == 0)
        {
            return new FormRecordCatalogContext(loadedCatalogs, new Dictionary<(Guid, Guid), FormCatalogItem>(), new Dictionary<(Guid, Guid), string>());
        }

        var chosenItemIds = questions
            .Where(q => q.CatalogId is { } cid && loadedCatalogs.TryGetValue(cid, out var cat) && cat.Source == FormCatalogSource.Manual)
            .SelectMany(q => byFieldId[q.FieldId].SelectMany(value => value.Choices ?? []).Select(choice => choice.ChoiceId))
            .Distinct()
            .ToArray();

        var loadedItems = (await catalogs.ListItemsAcrossCatalogsAsync(manualCatalogIds, chosenItemIds, ct))
            .ToDictionary(item => (item.CatalogId, item.Id));

        // T22 y guía B9: los textos de las opciones fuente de campos «De un catálogo» se leen por lote (una consulta por fuente).
        var sourceOptionTexts = new Dictionary<(Guid SourceCatalogId, Guid OptionId), string>();
        var wantedBySource = new Dictionary<Guid, HashSet<Guid>>();

        foreach (var item in loadedItems.Values)
        {
            if (!loadedCatalogs.TryGetValue(item.CatalogId, out var catalog)) continue;
            var activeCatalogFields = catalog.ReadFields()
                .Where(f => f.IsActive && f.Type == FormCatalogFieldType.Catalog && f.SourceCatalogId is not null)
                .ToArray();
            if (activeCatalogFields.Length == 0) continue;

            var itemFieldValues = item.ReadFieldValues();
            foreach (var field in activeCatalogFields)
            {
                if (itemFieldValues.TryGetValue(field.Key, out var raw)
                    && FormCatalogFieldValues.OptionIdOf(raw) is { } sourceOptionId)
                {
                    var sourceCatalogId = field.SourceCatalogId!.Value;
                    if (!wantedBySource.TryGetValue(sourceCatalogId, out var set))
                    {
                        set = [];
                        wantedBySource[sourceCatalogId] = set;
                    }
                    set.Add(sourceOptionId);
                }
            }
        }

        foreach (var (sourceCatalogId, optionIds) in wantedBySource)
        {
            var rows = await catalogReader.ListOptionsByIdsAsync(sourceCatalogId, [.. optionIds], ct);
            foreach (var row in rows)
            {
                sourceOptionTexts[(sourceCatalogId, row.Id)] = row.Text;
            }
        }

        return new FormRecordCatalogContext(loadedCatalogs, loadedItems, sourceOptionTexts);
    }
}
