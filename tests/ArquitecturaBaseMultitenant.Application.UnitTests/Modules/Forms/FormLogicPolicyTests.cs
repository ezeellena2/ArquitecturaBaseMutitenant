using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FormCatalogFilters = ArquitecturaBaseMultitenant.Domain.Forms.FormCatalogFilters;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormLogicPolicyTests
{
    [Fact]
    public void Map_formula_numbers_without_using_the_request_culture_and_preserve_empty_drafts()
    {
        var result = FormLogicPolicy.ReadCalculation(2, new FormCalculationInput([new("number", "1500.25")], null, 2));
        Assert.True(result.IsSuccess);
        Assert.Equal(1500.25m, Assert.Single(result.Value!.Tokens).Number);

        var incomplete = FormLogicPolicy.ReadCalculation(2, new FormCalculationInput([], null, 2));
        Assert.True(incomplete.IsSuccess);
        Assert.Empty(incomplete.Value!.Tokens);

        var invalid = FormLogicPolicy.ReadCalculation(2, new FormCalculationInput([new("number", "1500,25")], null, 2));
        Assert.Equal(FormDraftErrors.FormulaInvalidCode, invalid.Error.Code);
    }

    [Fact]
    public async Task Seal_minor_units_from_reference_data_and_keep_the_published_wire_tokens()
    {
        var policy = Policy(new Currencies(MinorUnits: 2));
        var draft = new FormDraftQuestionInput(null, FormQuestionType.Calculation, "Total", null, false,
            null, null, null, null, null, null, [],
            Calculation: new([new(FormFormulaTokenKind.Number, 1500.25m)], "ARS", 5));

        var result = await policy.SealCurrenciesAsync([draft], previousDraft: null, TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess);
        var calculation = Assert.Single(result.Value).Calculation;
        Assert.Equal(2, calculation!.Decimals);
        var response = FormLogicPolicy.DescribeCalculation(calculation);
        Assert.Equal("1500.25", Assert.Single(response!.Tokens!).Value);
        Assert.Equal("ARS", response.Currency);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(2, false)]
    public async Task Fail_for_missing_minor_units_or_disabled_currency(int? minorUnits, bool enabled)
    {
        var policy = Policy(new Currencies(minorUnits, enabled));
        var draft = new FormDraftQuestionInput(null, FormQuestionType.Calculation, "Total", null, false,
            null, null, null, null, null, null, [], Calculation: new([], "ARS", 2));

        var result = await policy.SealCurrenciesAsync([draft], previousDraft: null, TestContext.Current.CancellationToken);
        Assert.Equal(FormDraftErrors.FormulaInvalidCode, result.Error.Code);
    }

    [Fact]
    public async Task Keep_the_currency_precision_already_saved_with_the_same_question_and_currency()
    {
        var policy = Policy(InterfaceStub.Of<ICurrencyCatalog>([]));
        var field = Guid.NewGuid();
        var stored = new FormDraftQuestion(field, FormQuestionType.Calculation, "Total", null, false,
            null, null, null, null, null, null, [], Calculation: new([], "ARS", 2));
        var previous = FormDraft.Empty() with { Questions = [stored] };
        var input = new FormDraftQuestionInput(field, FormQuestionType.Calculation, "Nuevo título", null, false,
            null, null, null, null, null, null, [], Calculation: new([], "ARS", 0));

        var result = await policy.SealCurrenciesAsync([input], previous, TestContext.Current.CancellationToken);
        Assert.Equal(2, Assert.Single(result.Value).Calculation!.Decimals);
    }

    [Fact]
    public async Task Restricted_contact_picker_rejects_fresh_ids_and_preserves_previously_saved_ids()
    {
        var contacts = InterfaceStub.Of<IStructuredContactSource>(new()
        {
            [nameof(IStructuredContactSource.IsRestrictedForCurrentUserAsync)] = _ => Task.FromResult(true),
        });
        var catalog = FormCatalog.CreateContacts("Clientes", null, new FormCatalogFilters(1, [], false, null, null, null));
        var catalogReader = InterfaceStub.Of<IFormCatalogReader>(new()
        {
            [nameof(IFormCatalogReader.ListLogicReferencesAsync)] = _ => Task.FromResult<IReadOnlyList<FormCatalogLogicRow>>(
                [new(catalog.Id, catalog.Source, [], new Dictionary<Guid, bool>())]),
        });
        var policy = new FormLogicPolicy(new Currencies(2), InterfaceStub.Of<IFormCatalogRepository>([]), catalogReader,
            InterfaceStub.Of<IMemberDirectoryReader>([]), contacts);
        var option = Guid.NewGuid().ToString("D");
        var source = new FormDraftQuestion(Guid.NewGuid(), FormQuestionType.Choice, "Cliente", null, true,
            null, null, null, null, catalog.Id, null, []);
        var conditional = new FormDraftQuestion(Guid.NewGuid(), FormQuestionType.ShortText, "Nota", null, false,
            null, null, null, null, null, null, [], VisibleIf: [new(source.FieldId, "in", [option])]);
        var draft = FormDraft.Empty() with { Questions = [source, conditional] };

        var fresh = await policy.CheckCatalogReferencesAsync(draft, null, _ => Task.FromResult(true), TestContext.Current.CancellationToken);
        Assert.Equal(FormDraftErrors.ConditionInvalidCode, fresh?.Code);
        Assert.Null(await policy.CheckCatalogReferencesAsync(draft, draft, _ => Task.FromResult(false), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Saving_keeps_an_unchanged_condition_when_its_source_moves_to_a_manual_catalog_and_publishing_stops_it()
    {
        var catalog = FormCatalog.CreateManual("Productos", null, FormCatalogValueType.Text);
        var catalogReader = InterfaceStub.Of<IFormCatalogReader>(new()
        {
            [nameof(IFormCatalogReader.ListLogicReferencesAsync)] = _ => Task.FromResult<IReadOnlyList<FormCatalogLogicRow>>(
                [new(catalog.Id, catalog.Source, [], new Dictionary<Guid, bool> { [Guid.NewGuid()] = true })]),
        });
        var policy = new FormLogicPolicy(new Currencies(2), InterfaceStub.Of<IFormCatalogRepository>([]), catalogReader,
            InterfaceStub.Of<IMemberDirectoryReader>([]), InterfaceStub.Of<IStructuredContactSource>([]));
        var ownOption = Guid.NewGuid().ToString("D");
        var ownSource = new FormDraftQuestion(Guid.NewGuid(), FormQuestionType.Choice, "Producto", null, true,
            null, null, null, null, null, null, []);
        var conditional = new FormDraftQuestion(Guid.NewGuid(), FormQuestionType.ShortText, "Nota", null, false,
            null, null, null, null, null, null, [], VisibleIf: [new(ownSource.FieldId, "in", [ownOption])]);
        var previous = FormDraft.Empty() with { Questions = [ownSource, conditional] };
        var draft = FormDraft.Empty() with { Questions = [ownSource with { CatalogId = catalog.Id }, conditional] };
        var ct = TestContext.Current.CancellationToken;

        Assert.Null(await policy.CheckCatalogReferencesAsync(draft, previous, _ => Task.FromResult(true), ct));
        var fresh = await policy.CheckCatalogReferencesAsync(draft, null, _ => Task.FromResult(true), ct);
        Assert.Equal(FormDraftErrors.ConditionInvalidCode, fresh?.Code);
        var issue = Assert.Single(await policy.FindCatalogPublicationIssuesAsync(draft, ct));
        Assert.Equal((1, FormDraftErrors.ConditionInvalidCode), (issue.QuestionIndex, issue.Error.Code));
    }

    private static FormLogicPolicy Policy(ICurrencyCatalog currencies) => new(currencies,
        InterfaceStub.Of<IFormCatalogRepository>([]), InterfaceStub.Of<IFormCatalogReader>([]), InterfaceStub.Of<IMemberDirectoryReader>([]),
        InterfaceStub.Of<IStructuredContactSource>([]));

    private sealed record Currencies(int? MinorUnits, bool Enabled = true) : ICurrencyCatalog
    {
        public Task<IReadOnlyList<CurrencyCatalogEntry>> ListAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException("Read the requested currency by its key.");

        public Task<CurrencyCatalogEntry?> FindAsync(string code, CancellationToken cancellationToken) =>
            Task.FromResult<CurrencyCatalogEntry?>(code == "ARS" ? new(code, "032", MinorUnits, "$", Enabled, null, []) : null);
    }
}
