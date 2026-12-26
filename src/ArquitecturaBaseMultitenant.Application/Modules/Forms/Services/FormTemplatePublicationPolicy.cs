using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormTemplatePublicationPolicy(FormTemplateDraftBuilder builder, IStructuredFormChannel channel)
{
    public async Task<Result<FormDraft>> CheckShapeAsync(FormTemplateDraft? draft, CancellationToken ct)
    {
        if (draft is null || draft.Format != FormTemplateLimits.Format || !Enum.IsDefined(draft.Audience))
            return Invalid("draft");
        if (FindInvalidText(draft) is { } field) return Invalid(field);
        if (draft.Questions is null) return Invalid("questions");
        if (draft.Titles is null || draft.Titles.Any(title => title?.Text is null)) return Invalid("titles");
        if (draft.Catalogs is null || draft.Catalogs.Count > FormTemplateLimits.Catalogs) return Invalid("catalogs");
        if (draft.Rules is null || !HasRuleShape(draft.Rules)) return Invalid("rules");
        if (draft.PdfDesign is { } design && (!HasPdfShape(design) || Normalize(design).IsFailure)) return Invalid("pdfDesign");
        var catalogShape = FormTemplateCatalogPolicy.CheckShape(draft);
        if (catalogShape.IsFailure) return catalogShape.Error;
        var built = await builder.BuildAsync(draft, null, ct);
        return built.IsFailure ? Recode(built.Error, FormTemplateErrors.Invalid, "questions") : built;
    }

    public async Task<FormTemplatePublicationCheck> CheckAsync(FormTemplate template, FormTemplateVersion? current, CancellationToken ct)
    {
        var draft = FormTemplateDraft.Read(template.Draft);
        var previous = current is null ? null : FormTemplateDraft.Read(current.Snapshot);
        var expectedNumber = template.NextVersionNumber(current);
        var issues = new List<FormPublicationIssueResponse>();
        var checkedDraft = await CheckShapeAsync(draft, ct);
        Error? failure;
        IReadOnlyList<FormTemplateChange> changes = [];
        if (checkedDraft.IsFailure)
        {
            failure = AddIssues(issues, checkedDraft.Error, "draft");
        }
        else
        {
            failure = CheckContent(draft, checkedDraft.Value, issues);
            var channelFailure = CheckChannel(template.Id, expectedNumber, draft, checkedDraft.Value, issues);
            failure ??= channelFailure;
            changes = FormTemplateChangeBuilder.Build(draft, previous,
                current is not null && template.PublishedCategoryId is { } published && published != template.CategoryId);
        }

        if (failure is null && template.State == FormTemplateState.Published && !template.HasUnpublishedChanges)
            failure = FormTemplateErrors.NothingToPublish;
        return new FormTemplatePublicationCheck(new(failure is null, expectedNumber,
            // Las que se guardaron antes de que existiera la columna toman su última modificación.
            template.DraftSavedAtUtc ?? template.ModifiedAtUtc ?? template.CreatedAtUtc, [.. issues.Take(FormLimits.MaxPublicationIssues)], changes), failure);
    }

    private static Error? CheckContent(FormTemplateDraft draft, FormDraft form, List<FormPublicationIssueResponse> issues)
    {
        Error? failure = null;
        var complete = FormVersion.CheckCompleteness(draft.Name ?? "", form);
        if (complete.IsFailure) failure = AddIssues(issues, Recode(complete.Error, FormTemplateErrors.Incomplete, "name"), "name");
        if (string.IsNullOrWhiteSpace(draft.SuggestedPrefix))
            failure = AddIssues(issues, FieldErrors.On(FormTemplateErrors.Incomplete, "suggestedPrefix"), "suggestedPrefix", failure);

        var attachments = form.Questions.Sum(question => question.MaxFiles ?? 0);
        if (attachments > FormFileLimits.MaxFilesPerResponse)
            failure = AddIssues(issues, Recode(FormDraftErrors.TooManyFiles(attachments), FormTemplateErrors.Invalid, "questions"), "questions", failure);

        foreach (var issue in FormDraftLogic.FindPublicationIssues(form.Questions))
            failure = AddIssues(issues, Recode(issue.Error, FormTemplateErrors.Invalid, $"questions.{issue.QuestionIndex}"),
                $"questions.{issue.QuestionIndex}", failure);

        var catalogs = FormTemplateCatalogPolicy.Check(draft, form);
        if (catalogs.IsFailure) failure = AddIssues(issues, catalogs.Error, "catalogs", failure);
        else
        {
            var rules = FormTemplateRulePolicy.Check(draft, form);
            if (rules.IsFailure) failure = AddIssues(issues, Recode(rules.Error, FormTemplateErrors.Invalid, "rules"), "rules", failure);
        }

        if (draft.PdfDesign is { } pdf && !ValidPdf(pdf, form))
            failure = AddIssues(issues, Invalid("pdfDesign"), "pdfDesign", failure);

        return failure;
    }

    private Error? CheckChannel(Guid templateId, int number, FormTemplateDraft draft, FormDraft form, List<FormPublicationIssueResponse> issues)
    {
        if (!channel.IsAvailable || form.Questions.Count == 0) return null;
        var name = draft.Name ?? "";
        var version = FormStructuredVersionBuilder.ToStructuredVersion(templateId, Guid.Empty, number,
            draft.SuggestedPrefix ?? FormDefinition.DefaultPrefixRoot, name, form, FormPublicationPolicy.ComputeContentHash(name, form));
        var checkedChannel = channel.Check(version);
        var countBeforeChannel = issues.Count;
        issues.AddRange(checkedChannel.Issues.Select(FormStructuredVersionBuilder.ToIssueResponse));
        AddCatalogChannelIssues(draft, form, issues);
        return issues.Count == countBeforeChannel ? null : FormTemplateErrors.ChannelIssues;
    }

    private static void AddCatalogChannelIssues(FormTemplateDraft draft, FormDraft form, List<FormPublicationIssueResponse> issues)
    {
        var counts = draft.Catalogs.Where(catalog => catalog.Source == FormCatalogSource.Manual)
            .ToDictionary(catalog => catalog.CatalogRef, catalog => catalog.Items.Count);
        for (var index = 0; index < form.Questions.Count; index++)
        {
            var question = form.Questions[index];
            var limit = question.Type == FormQuestionType.MultiChoice ? FormLimits.MaxMultiChoiceOptions : FormLimits.MaxCatalogChoiceOptions;
            if (question.RecipientFilters is not { Count: > 0 } && question.CatalogId is { } id &&
                counts.TryGetValue(id, out var count) && count > limit)
            {
                issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null, $"questions.{index}.catalogRef",
                    FormDraftErrors.CatalogTooLargeCode, limit, count, WhatsApp: true));
            }
        }
    }

    /// <summary>El campo del primer texto propio de la plantilla que no sirve; <c>null</c> si están todos bien.</summary>
    private static string? FindInvalidText(FormTemplateDraft draft)
    {
        if (draft.Name?.Trim().Length > FormsTextLimits.FormName) return "name";
        if (draft.Description?.Trim().Length > FormTemplateLimits.Description) return "description";
        if (draft.SubmitLabel?.Trim().Length > FormsTextLimits.SubmitLabel) return "submitLabel";
        if (draft.SuggestedPrefix is { Length: > 0 } prefix && !FormDefinition.IsValidPrefix(prefix)) return "suggestedPrefix";
        return draft.SystemFolderKey is { } key && !FormFolder.IsValidSystemKey(key) ? "systemFolderKey" : null;
    }

    private static bool HasRuleShape(IReadOnlyList<FormTemplateRule> rules) =>
        rules.Count <= FormRuleSet.MaxRules && rules.All(rule =>
            rule is { Conditions.Count: <= FormRuleSet.MaxSteps, Actions.Count: <= FormRuleSet.MaxSteps } &&
            rule.Conditions.All(condition => condition is { Operator: not null, Values.Count: <= FormRecordCondition.MaxValues } &&
                condition.Values.All(value => value is null or { Length: <= FormsTextLimits.RecordTextValue })) &&
            rule.Actions.All(action => action is not null && !(action.Text?.Length > TextLimits.LongText)
                && !(action.RoleHint?.Length > TextLimits.ShortName)));

    private static bool HasPdfShape(FormTemplatePdfDesign pdf) =>
        pdf is { Name: not null, Sections.Count: <= FormDraft.MaxTitles, Signatures.Count: <= FormPdfDesignPolicy.MaxSignatures }
        && pdf.Sections.All(section => section is { FieldIds.Count: <= FormDraft.MaxQuestions + 1 });

    private static bool ValidPdf(FormTemplatePdfDesign pdf, FormDraft form)
    {
        var normalized = Normalize(pdf);
        return normalized.IsSuccess && FormPdfDesignPolicy.HasKnownFields(normalized.Value, form.Questions);
    }

    private static Result<FormPdfDesign> Normalize(FormTemplatePdfDesign pdf) =>
        FormPdfDesignPolicy.Normalize(new FormPdfDesign(pdf.Name, pdf.Style, null,
            pdf.IncludeOrganizationHeader, pdf.Sections, pdf.IncludePhotos, pdf.IncludeApprover, pdf.Signatures, pdf.Footer));

    private static Error AddIssues(List<FormPublicationIssueResponse> issues, Error error, string fallback, Error? first = null)
    {
        IEnumerable<string> paths = error is ValidationError validation ? validation.Errors.Keys : [fallback];
        issues.AddRange(paths.Select(path => new FormPublicationIssueResponse(null, null, null, path, error.Code, null, null)));
        return first ?? error;
    }

    private static ValidationError Recode(Error error, Error replacement, string fallback)
    {
        if (error is not ValidationError validation) return FieldErrors.On(replacement, fallback);
        var message = FormsTexts.Get(replacement.Code);
        return new ValidationError(replacement.Code, replacement.Description,
            validation.Errors.Keys.ToDictionary(path => path, _ => new[] { message }, StringComparer.Ordinal));
    }

    private static ValidationError Invalid(string path) => FieldErrors.On(FormTemplateErrors.Invalid, path);
}

internal sealed record FormTemplatePublicationCheck(FormTemplatePublicationCheckResponse Response, Error? Failure);
