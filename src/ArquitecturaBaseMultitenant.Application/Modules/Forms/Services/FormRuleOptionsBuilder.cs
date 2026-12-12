using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRuleOptionsBuilder(IFormCatalogReader catalogs, IRoleReader roles, IMemberDirectoryReader members, IMemberReader memberIds,
    IStructuredRecordActionChannel templates, FormOfferBuilder offers)
{
    public async Task<PagedResult<FormRuleRoleOptionResponse>> ListRolesAsync(FormRulePageRequest page, CancellationToken ct)
    {
        var result = await roles.ListAsync(new ListRolesRequest
        {
            Page = page.Page,
            PageSize = page.PageSize,
            Search = page.Search,
            Scope = RoleScopeFilter.Organization,
            Sort = "name"
        }, ct);
        return result.Map(role => new FormRuleRoleOptionResponse(role.Id, role.Name));
    }

    public async Task<PagedResult<FormRuleMemberOptionResponse>> ListMembersAsync(FormRulePageRequest page, CancellationToken ct)
    {
        var result = await members.ListAsync(new MemberDirectoryQuery(page.PageSize)
        {
            Active = [true],
            Search = page.Search,
            Offset = (page.Page - 1) * page.PageSize
        }, ct);
        var ids = await memberIds.ListUserIdsByMemberIdAsync([.. result.Rows.Select(row => row.MemberId)], ct);
        return new([.. result.Rows.Where(row => ids.ContainsKey(row.MemberId))
            .Select(row => new FormRuleMemberOptionResponse(ids[row.MemberId], row.Name))], page.Page, page.PageSize, result.Total);
    }

    public async Task<PagedResult<FormRuleTemplateOptionResponse>> ListTemplatesAsync(FormRulePageRequest page, CancellationToken ct) =>
        (await templates.ListTemplatesAsync(page, ct)).Map(TemplateOption);

    public async Task<IReadOnlyDictionary<Guid, string>> ReadAuthorsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        (await members.ListAccountsMatchingAsync(string.Empty, userIds, ct)).ToDictionary(row => row.UserId, row => row.Name);

    public async Task<Result<PagedResult<FormRuleQuestionOptionResponse>>> ListQuestionOptionsAsync(FormDraftQuestion question,
        FormRulePageRequest page, CancellationToken ct)
    {
        if (question.CatalogId is not { } source || await catalogs.FindAsync(source, ct) is not { } catalog)
            return FormRuleErrors.QuestionNotFound;
        if (!catalog.IsActive) return PagedResult.Empty<FormRuleQuestionOptionResponse>(page);
        if (catalog.Source == FormCatalogSource.Manual)
            return (await catalogs.ListEntryOptionsAsync(catalog.Id, [], null, page, ct))
                .Map(item => new FormRuleQuestionOptionResponse(item.Id, item.Text));
        if (catalog.Filters is null) return PagedResult.Empty<FormRuleQuestionOptionResponse>(page);
        return (await offers.ReadEntryDirectoryAsync(catalog, FormOfferFilterResolver.SampleRecipient, page, ct))
            .Map(item => new FormRuleQuestionOptionResponse(item.Id, item.Text));
    }

    public async Task<FormRulesResponse> DescribeAsync(string name, FormRuleSet? revision, IReadOnlyList<FormDraftQuestion> questions,
        bool hasPublishedVersion, CancellationToken ct)
    {
        var sealedRules = revision?.ReadRules() ?? [];
        var rules = sealedRules.Select(rule => rule.ToDefinition()).ToArray();
        var catalogRows = await LoadCatalogsAsync(questions, ct);
        var selected = await ReadSelectionsAsync(rules, questions, catalogRows, sealedRules, ct);
        var mapped = questions.Select(question => ToQuestionResponse(question, catalogRows)).ToArray();
        return new FormRulesResponse(name, revision?.Revision ?? 0, rules, mapped, selected, hasPublishedVersion);
    }

    public async Task<FormSuggestionSourceResponse> DescribeSuggestionSourceAsync(string name, bool appOnly,
        IReadOnlyList<FormDraftQuestion> questions, IReadOnlyList<FormSuggestion> suggestions, FormSuggestionSourceResponse? previous,
        CancellationToken ct)
    {
        var catalogRows = await LoadCatalogsAsync(questions, ct);
        var historical = (previous?.SelectedOptions ?? []).ToDictionary(option => (option.FieldId, option.Id), option => option.Label);
        var options = await ReadQuestionSelectionsAsync(suggestions.SelectMany(suggestion => suggestion.Conditions), questions,
            catalogRows, historical, ct);
        return new FormSuggestionSourceResponse(name, appOnly, [.. questions.Select(question => ToQuestionResponse(question, catalogRows))], options);
    }

    public async Task<Result<IReadOnlyList<FormRuleOptionLabel>>> CheckReferencesAsync(IReadOnlyList<FormRule> rules,
        IReadOnlyList<FormDraftQuestion> questions, IReadOnlyList<FormDraftQuestion> catalogQuestions,
        IReadOnlyList<FormSealedRule> previous, CancellationToken ct)
    {
        var catalogRows = await LoadCatalogsAsync(catalogQuestions, ct);
        var selected = await ReadSelectionsAsync(rules, questions, catalogRows, previous, ct);
        var invalid = CheckSelectedOptions(rules, selected.QuestionOptions)
            ?? await CheckActionsAsync(rules, selected, catalogRows, questions, ct);
        if (invalid is not null) return invalid;
        return Result.Success<IReadOnlyList<FormRuleOptionLabel>>([.. selected.QuestionOptions
            .Select(option => new FormRuleOptionLabel(option.FieldId, option.Id, option.Label))]);
    }

    private async Task<Dictionary<Guid, FormCatalogStoredRow>> LoadCatalogsAsync(IReadOnlyList<FormDraftQuestion> questions, CancellationToken ct) =>
        (await catalogs.ListEntryCatalogsAsync([.. questions.Select(question => question.CatalogId).OfType<Guid>().Distinct()], ct))
            .ToDictionary(row => row.Catalog.Id, row => row.Catalog);

    private async Task<FormRuleSelectedOptionsResponse> ReadSelectionsAsync(IReadOnlyList<FormRule> rules,
        IReadOnlyList<FormDraftQuestion> questions, IReadOnlyDictionary<Guid, FormCatalogStoredRow> catalogRows,
        IReadOnlyList<FormSealedRule> previous, CancellationToken ct)
    {
        var actions = rules.SelectMany(rule => rule.Actions).ToArray();
        var roleIds = RoleIds(actions);
        var users = UserIds(actions);
        IReadOnlyList<RoleRow> roleRows = roleIds.Length == 0 ? [] : await roles.ListByIdsAsync(roleIds, ct);
        IReadOnlyList<MemberDirectoryAccountRow> memberRows = users.Length == 0 ? [] : await members.ListAccountsMatchingAsync(string.Empty, users, ct);
        var templateIds = actions.Select(action => action.Template?.TemplateId).OfType<Guid>().Distinct().ToArray();
        IReadOnlyList<StructuredActionTemplate> templateRows = templateIds.Length == 0 ? [] : await templates.ListTemplatesByIdsAsync(templateIds, ct);
        var historical = previous.SelectMany(rule => rule.SelectedOptions ?? []).DistinctBy(option => (option.FieldId, option.Id))
            .ToDictionary(option => (option.FieldId, option.Id), option => option.Label);
        var options = await ReadQuestionSelectionsAsync(rules.SelectMany(rule => rule.Conditions), questions, catalogRows, historical, ct);
        return new([.. roleRows.Where(role => role.Scope == RoleScope.Organization).Select(role => new FormRuleRoleOptionResponse(role.Id, role.Name))],
            [.. memberRows.Select(member => new FormRuleMemberOptionResponse(member.UserId, member.Name))], [.. templateRows.Select(TemplateOption)], options);
    }

    private async Task<IReadOnlyList<FormRuleSelectedQuestionOptionResponse>> ReadQuestionSelectionsAsync(IEnumerable<FormRuleCondition> conditions,
        IReadOnlyList<FormDraftQuestion> questions, IReadOnlyDictionary<Guid, FormCatalogStoredRow> catalogRows,
        IReadOnlyDictionary<(Guid, Guid), string> historical, CancellationToken ct)
    {
        var byField = questions.ToDictionary(question => question.FieldId);
        var wanted = ChoiceKeys(conditions, byField).ToArray();
        if (wanted.Length == 0) return [];
        var chosenCatalogs = wanted.Select(item => byField[item.FieldId].CatalogId).OfType<Guid>().Distinct().ToArray();
        var manualIds = chosenCatalogs.Where(id => catalogRows.GetValueOrDefault(id)?.Source == FormCatalogSource.Manual).ToArray();
        var options = (await catalogs.ListOptionTextsByIdsAsync(manualIds, [.. wanted.Select(item => item.Id).Distinct()], ct))
            .ToDictionary(item => (item.CatalogId, item.Id), item => (item.Text, item.IsActive));
        await ReadDirectoryChoicesAsync(wanted, byField, catalogRows, options, ct);

        return [.. wanted.Select(item => ResolveOption(item, byField[item.FieldId], catalogRows, options, historical))];
    }

    private async Task ReadDirectoryChoicesAsync((Guid FieldId, Guid Id)[] wanted, Dictionary<Guid, FormDraftQuestion> byField,
        IReadOnlyDictionary<Guid, FormCatalogStoredRow> catalogRows, Dictionary<(Guid, Guid), (string Text, bool IsActive)> options,
        CancellationToken ct)
    {
        foreach (var group in wanted.Where(item => byField[item.FieldId].CatalogId is not null).GroupBy(item => byField[item.FieldId].CatalogId!.Value))
        {
            if (catalogRows.GetValueOrDefault(group.Key) is not { IsActive: true, Filters: not null } catalog || catalog.Source == FormCatalogSource.Manual)
                continue;
            var ids = group.Select(item => item.Id).Distinct().ToArray();
            var page = await offers.ReadEntryDirectoryAsync(catalog, FormOfferFilterResolver.SampleRecipient,
                new FormRulePageRequest { PageSize = ids.Length }, ct, ids);
            foreach (var option in page.Items) options[(group.Key, option.Id)] = (option.Text, true);
        }
    }

    private static FormRuleSelectedQuestionOptionResponse ResolveOption((Guid FieldId, Guid Id) key, FormDraftQuestion question,
        IReadOnlyDictionary<Guid, FormCatalogStoredRow> catalogs, Dictionary<(Guid, Guid), (string Text, bool IsActive)> options,
        IReadOnlyDictionary<(Guid, Guid), string> historical)
    {
        if (question.CatalogId is { } catalogId && options.TryGetValue((catalogId, key.Id), out var found))
            return new(key.FieldId, key.Id, found.Text, found.IsActive && catalogs.GetValueOrDefault(catalogId)?.IsActive == true);
        if (question.Options.FirstOrDefault(option => option.ChoiceId == key.Id) is { } fixedOption)
            return new(key.FieldId, key.Id, fixedOption.Label, true);
        return new(key.FieldId, key.Id, historical.GetValueOrDefault(key) ?? key.Id.ToString("D"), false);
    }

    private static ValidationError? CheckSelectedOptions(IReadOnlyList<FormRule> rules, IReadOnlyList<FormRuleSelectedQuestionOptionResponse> options)
    {
        var missing = options.Where(option => !option.Available).ToDictionary(option => (option.FieldId, option.Id));
        for (var index = 0; index < rules.Count; index++)
        {
            for (var conditionIndex = 0; conditionIndex < rules[index].Conditions.Count; conditionIndex++)
            {
                var condition = rules[index].Conditions[conditionIndex];
                foreach (var value in condition.Values)
                    if (FormConditionOperators.TryParseId(value, out var id) && missing.TryGetValue((condition.FieldId, id), out var option))
                        return FieldErrors.On(FormRuleErrors.OptionUnavailable, $"rules[{index}].conditions[{conditionIndex}]",
                            FormsTexts.Get("Rules.OptionLabelUnavailable").Replace("{0}", option.Label, StringComparison.Ordinal));
            }
        }
        return null;
    }

    private async Task<Error?> CheckActionsAsync(IReadOnlyList<FormRule> rules, FormRuleSelectedOptionsResponse selected,
        IReadOnlyDictionary<Guid, FormCatalogStoredRow> catalogRows, IReadOnlyList<FormDraftQuestion> questions, CancellationToken ct)
    {
        var users = UserIds([.. rules.SelectMany(rule => rule.Actions)]);
        var active = users.Length == 0 ? new HashSet<Guid>() : (await roles.ListActiveMembersAsync(users, ct)).Select(row => row.UserId).ToHashSet();
        var roleIds = selected.Roles.Select(role => role.Id).ToHashSet();
        var templateIds = selected.Templates.ToDictionary(template => template.Id);
        var byField = questions.ToDictionary(question => question.FieldId);
        for (var index = 0; index < rules.Count; index++)
        {
            for (var step = 0; step < rules[index].Actions.Count; step++)
            {
                var action = rules[index].Actions[step];
                if (!HasAvailableActionTarget(action, active, roleIds, templateIds, catalogRows, byField))
                    return FieldErrors.On(FormRuleErrors.Invalid, $"rules[{index}].actions[{step}]");
            }
        }
        return null;
    }

    private static bool HasAvailableActionTarget(FormRuleAction action, HashSet<Guid> active, HashSet<Guid> roleIds,
        Dictionary<Guid, FormRuleTemplateOptionResponse> templates, IReadOnlyDictionary<Guid, FormCatalogStoredRow> catalogs,
        Dictionary<Guid, FormDraftQuestion> questions)
    {
        var roleId = action.RoleId ?? action.EmailRecipient?.RoleId;
        var userId = action.UserId ?? action.EmailRecipient?.UserId;
        if (roleId is { } role && !roleIds.Contains(role) || userId is { } user && !active.Contains(user)) return false;
        if (action.FieldId is { } field && questions[field].CatalogId is { } catalogId
            && catalogs.GetValueOrDefault(catalogId) is not { Source: FormCatalogSource.Contacts, IsActive: true }) return false;
        return action.Template is not { } choice || templates.TryGetValue(choice.TemplateId, out var template)
            && choice.Variables.Count == template.Variables.Count && (!FormRulesPolicy.AttachesPdf(action) || template.DocumentHeader);
    }

    private static IEnumerable<(Guid FieldId, Guid Id)> ChoiceKeys(IEnumerable<FormRuleCondition> conditions,
        IReadOnlyDictionary<Guid, FormDraftQuestion> questions) => conditions
        .Where(condition => questions.GetValueOrDefault(condition.FieldId)?.Type is FormQuestionType.Choice or FormQuestionType.MultiChoice)
        .SelectMany(condition => condition.Values.Select(value => FormConditionOperators.TryParseId(value, out var id)
            ? (condition.FieldId, Id: id) : default)).Where(pair => pair.Id != Guid.Empty).Distinct();

    private static Guid[] RoleIds(FormRuleAction[] actions) => [.. actions.Select(action => action.RoleId ?? action.EmailRecipient?.RoleId).OfType<Guid>().Distinct()];
    private static Guid[] UserIds(FormRuleAction[] actions) => [.. actions.Select(action => action.UserId ?? action.EmailRecipient?.UserId).OfType<Guid>().Distinct()];

    private static FormRuleTemplateOptionResponse TemplateOption(StructuredActionTemplate template) => new(template.Id, template.Name,
        template.Language, template.DocumentHeader, [.. template.VariableLabels.Select(label => new FormRuleTemplateVariableResponse(label))]);

    private static FormRuleQuestionResponse ToQuestionResponse(FormDraftQuestion question, IReadOnlyDictionary<Guid, FormCatalogStoredRow> catalogs) =>
        new(question.FieldId, question.Type, question.Label, question.RowsOf)
        {
            HasCatalogOptions = question.CatalogId is not null ? true : null,
            Choices = question.Options.Count == 0 ? null : [.. question.Options.Select(option => new FormRuleQuestionChoiceResponse(option.ChoiceId, option.Label))],
            ContactCatalog = question.CatalogId is { } id && catalogs.GetValueOrDefault(id)?.Source == FormCatalogSource.Contacts ? true : null,
        };
}
