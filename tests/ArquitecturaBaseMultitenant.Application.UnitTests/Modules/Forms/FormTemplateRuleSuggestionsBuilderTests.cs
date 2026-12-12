using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormTemplateRuleSuggestionsBuilderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Catalog_suggestions_recognize_only_the_catalog_created_with_the_form(bool changed)
    {
        var field = Guid.CreateVersion7();
        var catalogRef = Guid.CreateVersion7();
        var originalCatalog = Guid.CreateVersion7();
        var currentCatalog = changed ? Guid.CreateVersion7() : originalCatalog;
        var option = Guid.CreateVersion7();
        var question = new FormDraftQuestion(field, FormQuestionType.Choice, "Visita", null, false, null, null, null, null,
            currentCatalog, null, []);
        var template = new FormTemplateDraft("Visita", null, "VIS", "Enviar", FormAudience.Employees,
            [new(field, FormQuestionType.Choice, "Visita", false, CatalogRef: catalogRef)], [], [],
            [new(FormRuleEvent.Received, [new(field, "in", ["Inicial"], catalogRef)], [new(FormRuleActionKind.RequestApproval, "Supervisión")])]);
        var reader = new CatalogReader(template.ToPackage().Json,
            new FormSuggestedOptionRow(currentCatalog, FormCatalogItem.NormalizeCode("Inicial"), option, "Inicial", true));
        var draft = FormDraft.Empty() with { SourceTemplateCatalogs = new Dictionary<Guid, Guid> { [catalogRef] = originalCatalog } };
        var form = new FormStoredDetailRow(Guid.CreateVersion7(), "Visita", "VIS", false, FormAudience.Employees, draft.ToJson(),
            null, null, new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc), null, 1, null, null, 0)
        {
            SourceTemplateId = Guid.CreateVersion7(),
            SourceTemplateVersion = 1,
        };
        var empty = new FormRulesResponse("Visita", 0, [], [], new([], [], [], []), false);

        var result = await new FormTemplateRuleSuggestionsBuilder(reader).ApplyAsync(form, [question], empty,
            TestContext.Current.CancellationToken);

        var condition = Assert.Single(Assert.Single(result.SuggestedRules!).Conditions);
        Assert.Equal(changed, condition.Unavailable);
        Assert.Equal(changed ? "Inicial" : option.ToString("D"), Assert.Single(condition.Values));
        Assert.Equal(changed ? 0 : 1, result.SelectedOptions.QuestionOptions.Count);
    }

    [Fact]
    public async Task Without_the_catalog_map_the_copied_question_resolves_its_catalog()
    {
        var field = Guid.CreateVersion7();
        var catalogRef = Guid.CreateVersion7();
        var catalog = Guid.CreateVersion7();
        var option = Guid.CreateVersion7();
        var question = new FormDraftQuestion(field, FormQuestionType.Choice, "Visita", null, false, null, null, null, null,
            catalog, null, []);
        var template = new FormTemplateDraft("Visita", null, "VIS", "Enviar", FormAudience.Employees,
            [new(field, FormQuestionType.Choice, "Visita", false, CatalogRef: catalogRef)], [], [],
            [new(FormRuleEvent.Received, [new(field, "in", ["Inicial"], catalogRef)], [new(FormRuleActionKind.RequestApproval, "Supervisión")])]);
        var reader = new CatalogReader(template.ToPackage().Json,
            new FormSuggestedOptionRow(catalog, FormCatalogItem.NormalizeCode("Inicial"), option, "Inicial", true));
        // Un borrador que guardó la versión anterior durante el despliegue perdió el mapa de catálogos.
        var form = new FormStoredDetailRow(Guid.CreateVersion7(), "Visita", "VIS", false, FormAudience.Employees, FormDraft.Empty().ToJson(),
            null, null, new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc), null, 1, null, null, 0)
        {
            SourceTemplateId = Guid.CreateVersion7(),
            SourceTemplateVersion = 1,
        };
        var empty = new FormRulesResponse("Visita", 0, [], [], new([], [], [], []), false);

        var result = await new FormTemplateRuleSuggestionsBuilder(reader).ApplyAsync(form, [question], empty,
            TestContext.Current.CancellationToken);

        var condition = Assert.Single(Assert.Single(result.SuggestedRules!).Conditions);
        Assert.False(condition.Unavailable);
        Assert.Equal(option.ToString("D"), Assert.Single(condition.Values));
    }

    private sealed class CatalogReader(string snapshot, FormSuggestedOptionRow option) : IFormTemplateSuggestionReader
    {
        public Task<string?> FindSnapshotAsync(Guid templateId, int version, CancellationToken ct) => Task.FromResult<string?>(snapshot);

        public Task<IReadOnlyList<FormSuggestedOptionRow>> ListOptionsAsync(IReadOnlyCollection<FormSuggestionOptionKey> keys,
            CancellationToken ct) => Task.FromResult<IReadOnlyList<FormSuggestedOptionRow>>(
                keys.Contains(new FormSuggestionOptionKey(option.CatalogId, option.Code)) ? [option] : []);
    }
}
