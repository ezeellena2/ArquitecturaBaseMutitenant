using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Valida la respuesta recibida contra la versión sellada, comprueba idempotencia por <c>SourceKey</c>, revalida membresía, permiso y
/// audiencia, bloquea catálogos a mano y sus fuentes para verificar vigencia de opciones y sellar <c>ChoiceFields</c> con lectura en lote
/// de opciones fuente (sin N+1), y persiste <see cref="FormRecord"/> y <see cref="FormRecordValue"/> dentro de la UoW del servicio
/// (E14, §6.7, §6b.3, T20 y T22).
/// </summary>
internal sealed class FormRecordWriter(
    IFormRecordRepository records,
    IFormCatalogRepository catalogs,
    IFormCatalogReader catalogReader,
    FormRecordNumberIssuer numberIssuer,
    IPermissionService permissions,
    IUserStatusReader users,
    IMemberReader members,
    ICompanyMembershipReader companyMemberships)
{
    private const string WhatsAppChannel = "whatsapp";
    private const int DefaultShortTextMax = 80;
    private const int DefaultLongTextMax = 600;
    private const int MaxNumberIntegerDigits = 15;

    public async Task<Result<FormStoredRecordSnapshotRow>> WriteAsync(
        StructuredRecordCapture capture,
        DateTime nowUtc,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(capture.SourceKey) || capture.VersionId == Guid.Empty)
        {
            return FormRecordErrors.InvalidResponse;
        }

        if (await records.GetBySourceKeyAsync(capture.SourceKey, ct) is { } existing)
        {
            return await MatchExistingRecordAsync(existing, capture, ct);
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

        var definition = await records.GetDefinitionAsync(version.DefinitionId, ct);
        if (definition is null)
        {
            return FormRecordErrors.InvalidResponse;
        }

        var respondentCheck = await RevalidateRespondentAsync(capture.Respondent, version.Audience, ct);
        if (respondentCheck.IsFailure)
        {
            return respondentCheck.Error;
        }

        var questions = version.ReadQuestions();
        var byFieldId = new Dictionary<Guid, StructuredCapturedValue>(capture.Values.Count);
        foreach (var val in capture.Values)
        {
            if (val is null || !byFieldId.TryAdd(val.FieldId, val))
            {
                return FormRecordErrors.InvalidResponse;
            }
        }

        var questionIds = questions.Select(q => q.FieldId).ToHashSet();
        if (byFieldId.Keys.Any(id => !questionIds.Contains(id)))
        {
            return FormRecordErrors.InvalidResponse;
        }

        // El estado del formulario antes que los catálogos, en el mismo orden que publicar y guardar el borrador: si no, una
        // respuesta y una publicación nueva que usan el mismo catálogo se traban entre sí.
        if (await records.LockStateAsync(definition.Id, ct) is null)
        {
            return FormRecordErrors.InvalidResponse;
        }

        var catalogContext = await LockAndLoadCatalogContextAsync(questions, byFieldId, ct);
        var prepared = PrepareValues(questions, byFieldId, catalogContext);
        if (prepared.IsFailure)
        {
            return prepared.Error;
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
                WhatsAppChannel,
                capture.Respondent.UserId!.Value,
                respondentCheck.Value,
                submittedAtUtc,
                nowUtc)
            : FormRecord.CreateContact(
                definition.Id,
                version.Id,
                numberResult.Value,
                capture.SourceKey,
                WhatsAppChannel,
                capture.Respondent.ContactId!.Value,
                submittedAtUtc,
                nowUtc);

        var entities = prepared.Value.ValueFactories.Select(factory => factory(record.Id)).ToArray();
        records.Add(record);
        records.AddValues(entities);
        if (prepared.Value.SealedCatalogFields.Count > 0)
        {
            var catalogFieldRows = prepared.Value.SealedCatalogFields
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
            await records.AddCatalogFieldsAsync(catalogFieldRows, ct);
        }

        return new FormStoredRecordSnapshotRow(
            record.Id,
            definition.Id,
            version.Id,
            version.Number,
            definition.Prefix,
            version.Name,
            record.Number,
            record.SourceKey,
            record.RespondentKind,
            record.RespondentUserId,
            record.RespondentContactId,
            version.QuestionsJson,
            [
                .. entities.Select(v => new FormStoredRecordValueRow(
                    v.RecordId,
                    v.FieldId,
                    v.Position,
                    v.Type,
                    v.TextValue,
                    v.NumberValue,
                    v.DateValue,
                    v.BoolValue,
                    v.ChoiceId,
                    v.ChoiceLabel,
                    v.CatalogId,
                    v.ChoiceCode,
                    v.ChoiceDetail,
                    v.ChoiceValue)),
            ]);
    }

    internal static bool MatchesExistingSnapshot(FormStoredRecordSnapshotRow snapshot, StructuredRecordCapture capture)
    {
        if (snapshot.VersionId != capture.VersionId) return false;
        if (capture.DefinitionId != Guid.Empty && snapshot.DefinitionId != capture.DefinitionId) return false;

        var expectedKind = capture.Respondent.Kind == StructuredRecipientKind.Member
            ? FormRespondentKind.Member
            : FormRespondentKind.Contact;
        if (snapshot.RespondentKind != expectedKind) return false;
        if (expectedKind == FormRespondentKind.Member && snapshot.RespondentUserId is not null && snapshot.RespondentUserId != capture.Respondent.UserId)
            return false;
        if (expectedKind == FormRespondentKind.Contact && snapshot.RespondentContactId != capture.Respondent.ContactId)
            return false;

        var storedByField = snapshot.Values
            .GroupBy(v => v.FieldId)
            .ToDictionary(g => g.Key, g => g.OrderBy(v => v.Position).ToArray());

        var capturedNonEmpty = capture.Values
            .Where(v => v.Text is not null || v.Number is not null || v.Date is not null || v.Bool is not null || v.Choices is { Count: > 0 })
            .ToArray();

        if (storedByField.Count != capturedNonEmpty.Length) return false;

        foreach (var incoming in capturedNonEmpty)
        {
            if (!storedByField.TryGetValue(incoming.FieldId, out var storedRows)) return false;
            if (!MatchesFieldRows(storedRows, incoming)) return false;
        }

        return true;
    }

    private static bool MatchesFieldRows(FormStoredRecordValueRow[] storedRows, StructuredCapturedValue incoming)
    {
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
        if (incoming.Text is not null) return string.Equals(row.TextValue, incoming.Text, StringComparison.Ordinal);
        if (incoming.Number is not null) return row.NumberValue == incoming.Number;
        if (incoming.Date is not null) return row.DateValue == incoming.Date;
        if (incoming.Bool is not null) return row.BoolValue == incoming.Bool;
        return false;
    }

    private async Task<Result<FormStoredRecordSnapshotRow>> MatchExistingRecordAsync(
        FormRecord existing,
        StructuredRecordCapture capture,
        CancellationToken ct)
    {
        var version = await records.GetVersionAsync(existing.VersionId, ct);
        var definition = await records.GetDefinitionAsync(existing.DefinitionId, ct);
        if (version is null || definition is null) return FormRecordErrors.InvalidResponse;

        var values = await records.ListValuesByRecordIdAsync(existing.Id, ct);
        var snapshot = new FormStoredRecordSnapshotRow(
            existing.Id,
            existing.DefinitionId,
            existing.VersionId,
            version.Number,
            definition.Prefix,
            version.Name,
            existing.Number,
            existing.SourceKey,
            existing.RespondentKind,
            existing.RespondentUserId,
            existing.RespondentContactId,
            version.QuestionsJson,
            [
                .. values.Select(v => new FormStoredRecordValueRow(
                    v.RecordId,
                    v.FieldId,
                    v.Position,
                    v.Type,
                    v.TextValue,
                    v.NumberValue,
                    v.DateValue,
                    v.BoolValue,
                    v.ChoiceId,
                    v.ChoiceLabel,
                    v.CatalogId,
                    v.ChoiceCode,
                    v.ChoiceDetail,
                    v.ChoiceValue)),
            ]);

        return MatchesExistingSnapshot(snapshot, capture)
            ? snapshot
            : FormRecordErrors.ReplayConflict;
    }

    private async Task<Result<IReadOnlyList<Guid>>> RevalidateRespondentAsync(
        StructuredRecipient respondent,
        FormAudience audience,
        CancellationToken ct)
    {
        if (respondent.Kind == StructuredRecipientKind.Member)
        {
            if (audience is not (FormAudience.Employees or FormAudience.Both))
            {
                return FormRecordErrors.NotAllowed;
            }

            if (respondent.UserId is not { } userId || userId == Guid.Empty)
            {
                return FormRecordErrors.NotAllowed;
            }

            if (await users.GetStatusAsync(userId, ct) != UserStatus.Active)
            {
                return FormRecordErrors.NotAllowed;
            }

            var member = await members.FindByUserIdAsync(userId, ct);
            if (member is null || member.Status != MemberStatus.Active)
            {
                return FormRecordErrors.NotAllowed;
            }

            if (!await permissions.HasPermissionAsync(userId, Permissions.Forms.RecordsCreate, ct))
            {
                return FormRecordErrors.NotAllowed;
            }

            var activeCompanies = await companyMemberships.ListActiveForUserAsync(userId, ct);
            return Result.Success<IReadOnlyList<Guid>>([.. activeCompanies.Select(c => c.CompanyId)]);
        }

        if (respondent.Kind == StructuredRecipientKind.Contact)
        {
            if (audience is not (FormAudience.Customers or FormAudience.Both)
                || respondent.ContactId is not { } contactId
                || contactId == Guid.Empty)
            {
                return FormRecordErrors.NotAllowed;
            }

            return Result.Success<IReadOnlyList<Guid>>([]);
        }

        return FormRecordErrors.NotAllowed;
    }

    private async Task<LockedCatalogContext> LockAndLoadCatalogContextAsync(
        IReadOnlyList<FormDraftQuestion> questions,
        Dictionary<Guid, StructuredCapturedValue> byFieldId,
        CancellationToken ct)
    {
        var referencedCatalogIds = questions
            .Where(q => q.CatalogId is not null && byFieldId.TryGetValue(q.FieldId, out var v) && v.Choices is { Count: > 0 })
            .Select(q => q.CatalogId!.Value)
            .Distinct()
            .ToArray();

        if (referencedCatalogIds.Length == 0)
        {
            return LockedCatalogContext.Empty;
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
            return new LockedCatalogContext(loadedCatalogs, new Dictionary<(Guid, Guid), FormCatalogItem>(), new Dictionary<(Guid, Guid), string>());
        }

        var chosenItemIds = questions
            .Where(q => q.CatalogId is { } cid && loadedCatalogs.TryGetValue(cid, out var cat) && cat.Source == FormCatalogSource.Manual)
            .SelectMany(q => byFieldId.TryGetValue(q.FieldId, out var val) && val.Choices is { } list
                ? list.Select(c => c.ChoiceId)
                : [])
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

        return new LockedCatalogContext(loadedCatalogs, loadedItems, sourceOptionTexts);
    }

    private static Result<PreparedCapture> PrepareValues(
        IReadOnlyList<FormDraftQuestion> questions,
        Dictionary<Guid, StructuredCapturedValue> byFieldId,
        LockedCatalogContext catalogContext)
    {
        var factories = new List<Func<Guid, FormRecordValue>>(questions.Count);
        var sealedCatalogFields = new Dictionary<(Guid FieldId, Guid CatalogFieldId), FormCatalogField>();

        foreach (var question in questions)
        {
            byFieldId.TryGetValue(question.FieldId, out var captured);
            var step = PrepareQuestionValues(question, captured, catalogContext, factories, sealedCatalogFields);
            if (step.IsFailure) return step.Error;
        }

        return new PreparedCapture(factories, sealedCatalogFields);
    }

    private static Result PrepareQuestionValues(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        LockedCatalogContext catalogContext,
        List<Func<Guid, FormRecordValue>> factories,
        Dictionary<(Guid FieldId, Guid CatalogFieldId), FormCatalogField> sealedCatalogFields)
    {
        return question.Type switch
        {
            FormQuestionType.ShortText or FormQuestionType.LongText => PrepareTextValue(question, captured, factories),
            FormQuestionType.Number => PrepareNumberValue(question, captured, factories),
            FormQuestionType.Date => PrepareDateValue(question, captured, factories),
            FormQuestionType.YesNo => PrepareYesNoValue(question, captured, factories),
            FormQuestionType.Choice or FormQuestionType.MultiChoice =>
                PrepareChoiceValues(question, captured, catalogContext, factories, sealedCatalogFields),
            _ => FormRecordErrors.InvalidResponse,
        };
    }

    private static Result PrepareTextValue(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        List<Func<Guid, FormRecordValue>> factories)
    {
        if (captured is not null && (captured.Number is not null || captured.Date is not null || captured.Bool is not null || captured.Choices is not null))
            return FormRecordErrors.InvalidResponse;

        var raw = captured?.Text;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return question.Required ? FormRecordErrors.InvalidResponse : Result.Success();
        }

        if (raw.Contains('\0', StringComparison.Ordinal))
        {
            return FormRecordErrors.InvalidResponse;
        }

        var trimmed = raw.Trim();
        var max = question.MaxLength ?? (question.Type == FormQuestionType.ShortText ? DefaultShortTextMax : DefaultLongTextMax);
        if (trimmed.Length > max || trimmed.Length > FormsTextLimits.RecordTextValue)
        {
            return FormRecordErrors.InvalidResponse;
        }

        var fieldId = question.FieldId;
        var type = question.Type;
        factories.Add(recordId => FormRecordValue.ForText(recordId, fieldId, type, trimmed));
        return Result.Success();
    }

    private static Result PrepareNumberValue(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        List<Func<Guid, FormRecordValue>> factories)
    {
        if (captured is not null && (captured.Text is not null || captured.Date is not null || captured.Bool is not null || captured.Choices is not null))
            return FormRecordErrors.InvalidResponse;

        if (captured?.Number is not { } number)
        {
            return question.Required ? FormRecordErrors.InvalidResponse : Result.Success();
        }

        var canonical = FormCatalogValueText.Number(number);
        var unsigned = canonical.StartsWith('-') ? canonical[1..] : canonical;
        var dot = unsigned.IndexOf('.', StringComparison.Ordinal);
        var intPart = dot < 0 ? unsigned : unsigned[..dot];
        var decPart = dot < 0 ? string.Empty : unsigned[(dot + 1)..];
        var allowedDecimals = question.Decimals ?? 0;

        if (intPart.TrimStart('0').Length > MaxNumberIntegerDigits || decPart.TrimEnd('0').Length > allowedDecimals)
        {
            return FormRecordErrors.InvalidResponse;
        }

        var fieldId = question.FieldId;
        factories.Add(recordId => FormRecordValue.ForNumber(recordId, fieldId, number));
        return Result.Success();
    }

    private static Result PrepareDateValue(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        List<Func<Guid, FormRecordValue>> factories)
    {
        if (captured is not null && (captured.Text is not null || captured.Number is not null || captured.Bool is not null || captured.Choices is not null))
            return FormRecordErrors.InvalidResponse;

        if (captured?.Date is not { } date)
        {
            return question.Required ? FormRecordErrors.InvalidResponse : Result.Success();
        }

        var fieldId = question.FieldId;
        factories.Add(recordId => FormRecordValue.ForDate(recordId, fieldId, date));
        return Result.Success();
    }

    private static Result PrepareYesNoValue(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        List<Func<Guid, FormRecordValue>> factories)
    {
        if (captured is not null && (captured.Text is not null || captured.Number is not null || captured.Date is not null || captured.Choices is not null))
            return FormRecordErrors.InvalidResponse;

        if (captured?.Bool is not { } boolean)
        {
            return question.Required ? FormRecordErrors.InvalidResponse : Result.Success();
        }

        var fieldId = question.FieldId;
        factories.Add(recordId => FormRecordValue.ForYesNo(recordId, fieldId, boolean));
        return Result.Success();
    }

    private static Result PrepareChoiceValues(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        LockedCatalogContext catalogContext,
        List<Func<Guid, FormRecordValue>> factories,
        Dictionary<(Guid FieldId, Guid CatalogFieldId), FormCatalogField> sealedCatalogFields)
    {
        if (captured is not null && (captured.Text is not null || captured.Number is not null || captured.Date is not null || captured.Bool is not null))
            return FormRecordErrors.InvalidResponse;

        var choices = captured?.Choices;
        var min = question.Type == FormQuestionType.MultiChoice
            ? (question.MinSelections ?? (question.Required ? 1 : 0))
            : (question.Required ? 1 : 0);
        var max = question.Type == FormQuestionType.MultiChoice
            ? (question.MaxSelections ?? FormDraft.MaxMultiChoiceOptions)
            : 1;

        if (choices is null || choices.Count == 0)
        {
            return min > 0 ? FormRecordErrors.InvalidResponse : Result.Success();
        }

        if (choices.Count < min || choices.Count > max || choices.Count > FormDraft.MaxMultiChoiceOptions)
        {
            return FormRecordErrors.InvalidResponse;
        }

        var seenIds = new HashSet<Guid>();
        var ownOptions = question.CatalogId is null
            ? question.Options.ToDictionary(opt => opt.ChoiceId, opt => opt.Label)
            : null;

        for (var pos = 0; pos < choices.Count; pos++)
        {
            var chosen = choices[pos];
            if (chosen is null || chosen.ChoiceId == Guid.Empty || !seenIds.Add(chosen.ChoiceId))
            {
                return FormRecordErrors.InvalidResponse;
            }

            var position = (short)pos;
            var fieldId = question.FieldId;
            var type = question.Type;

            if (question.CatalogId is not { } catalogId)
            {
                if (!ownOptions!.TryGetValue(chosen.ChoiceId, out var ownLabel))
                {
                    return FormRecordErrors.InvalidResponse;
                }

                var choiceId = chosen.ChoiceId;
                factories.Add(recordId => FormRecordValue.ForChoice(recordId, fieldId, type, position, choiceId, ownLabel));
                continue;
            }

            if (chosen.CatalogId is not null && chosen.CatalogId != catalogId)
            {
                return FormRecordErrors.InvalidResponse;
            }

            if (!catalogContext.Catalogs.TryGetValue(catalogId, out var catalog))
            {
                return FormRecordErrors.OptionWithdrawn(question.Label);
            }

            string? sealedChoiceFieldsJson = null;
            if (catalog.Source == FormCatalogSource.Manual)
            {
                // T20: en un catálogo a mano, la opción debe seguir activa bajo el bloqueo del catálogo; si no, OptionWithdrawn sin emitir número.
                if (!catalog.IsActive
                    || !catalogContext.Items.TryGetValue((catalogId, chosen.ChoiceId), out var item)
                    || !item.IsActive)
                {
                    return FormRecordErrors.OptionWithdrawn(question.Label);
                }

                sealedChoiceFieldsJson = SealItemFields(
                    catalog,
                    item,
                    catalogContext.SourceOptionTexts,
                    question.FieldId,
                    sealedCatalogFields);
            }

            if (string.IsNullOrWhiteSpace(chosen.Label))
            {
                return FormRecordErrors.InvalidResponse;
            }

            var capturedChoiceId = chosen.ChoiceId;
            var capturedLabel = chosen.Label;
            var capturedCode = chosen.Code;
            var capturedDetail = chosen.Detail;
            var capturedValue = chosen.Value;
            factories.Add(recordId => FormRecordValue.ForChoice(
                recordId,
                fieldId,
                type,
                position,
                capturedChoiceId,
                capturedLabel,
                catalogId,
                capturedCode,
                capturedDetail,
                capturedValue,
                sealedChoiceFieldsJson));
        }

        return Result.Success();
    }

    private static string? SealItemFields(
        FormCatalog catalog,
        FormCatalogItem item,
        IReadOnlyDictionary<(Guid SourceCatalogId, Guid OptionId), string> sourceOptionTexts,
        Guid questionFieldId,
        Dictionary<(Guid FieldId, Guid CatalogFieldId), FormCatalogField> sealedCatalogFields)
    {
        var activeFields = catalog.ReadFields().Where(f => f.IsActive).OrderBy(f => f.Position).ToArray();
        if (activeFields.Length == 0) return null;

        var storedValues = item.ReadFieldValues();
        var sealedList = new List<FormSealedChoiceField>(activeFields.Length);

        foreach (var field in activeFields)
        {
            if (!storedValues.TryGetValue(field.Key, out var raw) || FormCatalogFieldValues.IsBlank(raw))
            {
                continue;
            }

            JsonElement sealedValue;
            if (field.Type == FormCatalogFieldType.Catalog && field.SourceCatalogId is { } sourceCatalogId)
            {
                if (FormCatalogFieldValues.OptionIdOf(raw) is not { } sourceOptionId
                    || !sourceOptionTexts.TryGetValue((sourceCatalogId, sourceOptionId), out var sourceText))
                {
                    continue;
                }

                sealedValue = JsonSerializer.SerializeToElement(sourceText);
            }
            else
            {
                sealedValue = raw;
            }

            sealedList.Add(new FormSealedChoiceField(field.Id, field.Key, field.Name, field.Type, sealedValue));
            sealedCatalogFields[(questionFieldId, field.Id)] = field;
        }

        return sealedList.Count == 0 ? null : FormSealedChoiceField.ToJson(sealedList);
    }

    private sealed record PreparedCapture(
        List<Func<Guid, FormRecordValue>> ValueFactories,
        Dictionary<(Guid FieldId, Guid CatalogFieldId), FormCatalogField> SealedCatalogFields);

    private sealed record LockedCatalogContext(
        IReadOnlyDictionary<Guid, FormCatalog> Catalogs,
        IReadOnlyDictionary<(Guid CatalogId, Guid ItemId), FormCatalogItem> Items,
        IReadOnlyDictionary<(Guid SourceCatalogId, Guid OptionId), string> SourceOptionTexts)
    {
        public static LockedCatalogContext Empty { get; } = new(
            new Dictionary<Guid, FormCatalog>(),
            new Dictionary<(Guid, Guid), FormCatalogItem>(),
            new Dictionary<(Guid, Guid), string>());
    }
}
