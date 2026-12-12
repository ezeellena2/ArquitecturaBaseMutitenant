using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Copia un formulario (E17, decisión 74): propone el nombre y el prefijo de la copia y, dentro de la UoW de
/// <see cref="FormDefinitionService"/>, crea la definición nueva con el borrador del original tal cual (<see cref="FormDefinition.CreateCopy"/>)
/// y su fila de estado en cero: sin versiones, publicaciones ni respuestas. Sirve también con uno dado de baja; uno borrado o ajeno
/// responde <see cref="FormDefinitionErrors.NotFound"/>.
/// </summary>
internal sealed class FormDefinitionCopyCreator(
    IFormReader reader,
    IFormDefinitionRepository definitions,
    IFormCatalogRepository catalogs,
    FormPrefixResolver prefixes,
    IFormRuleRepository rules,
    IFormSuggestionRepository suggestions,
    IFormPdfDesignRepository pdf,
    ICurrentUser currentUser,
    TimeProvider clock)
{
    internal const string NameKey = "Copy.Name";

    /// <summary>«&lt;nombre&gt; (copia)» en la cultura del pedido y el primer prefijo libre desde el del original, contando los borrados.</summary>
    public async Task<Result<FormCopyProposalResponse>> ProposeAsync(Guid formId, CancellationToken ct)
    {
        var original = await reader.FindAsync(formId, ct);
        if (original is null) return FormDefinitionErrors.NotFound;
        return new FormCopyProposalResponse(ProposeName(original.Name), await prefixes.ProposeCopyAsync(original.Prefix, ct));
    }

    /// <summary>
    /// Dentro de la UoW, en el orden de guardar el borrador: la fila de estado del original, así nadie le cambia el borrador mientras
    /// se copia, después sus catálogos, como al publicar, y el prefijo. Un prefijo ocupado, también por uno borrado, da
    /// <see cref="FormDefinitionErrors.PrefixTaken"/>; el choque del índice entre dos copias a la vez lo traduce el servicio.
    /// </summary>
    public async Task<Result<FormDefinition>> CopyAsync(CopyFormRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await definitions.LockStateAsync(request.FormId, ct) is not { } originalState) return FormDefinitionErrors.NotFound;
        var original = await reader.FindAsync(request.FormId, ct);
        if (original is null) return FormDefinitionErrors.NotFound;

        var draft = FormDraft.FromJson(original.DraftJson);
        Guid[] catalogIds = [.. draft.Questions.Select(question => question.CatalogId).OfType<Guid>().Distinct()];
        if (catalogIds.Length > 0) await catalogs.LockAsync(catalogIds, ct);
        await definitions.LockPrefixAsync(ct);

        var prefix = await prefixes.ResolveForCreateAsync(request.Name, request.Prefix, ct);
        if (prefix.IsFailure) return prefix.Error;
        var copy = FormDefinition.CreateCopy(request.Name, prefix.Value, draft);
        if (copy.IsFailure) return copy.Error;
        var copiedOffer = copy.Value.SetOfferWhen(original.OfferWhen);
        if (copiedOffer.IsFailure) return copiedOffer.Error;

        definitions.Add(copy.Value);
        var copyState = FormDefinitionState.Create(copy.Value.Id);
        await CopyWorkflowAsync(originalState, copyState, copy.Value.Name, ct);
        definitions.AddState(copyState);
        return copy.Value;
    }

    private async Task CopyWorkflowAsync(FormDefinitionState original, FormDefinitionState copy, string copyName, CancellationToken ct)
    {
        if (original.ActiveRuleSetId is null && original.ActivePdfDesignId is null && original.ActiveSuggestionSetId is null) return;
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Copying form revisions needs a signed-in person.");
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (original.ActiveRuleSetId is { } ruleSetId && await rules.FindByIdAsync(ruleSetId, ct) is { } configured)
        {
            var sealedRules = configured.ReadRules();
            var revision = FormRuleSet.Seal(copy.DefinitionId, 1, [.. sealedRules.Select(rule => rule.ToDefinition())], userId, nowUtc,
                FormDraft.QuestionsFromJson(configured.QuestionsJson), [.. sealedRules.SelectMany(rule => rule.SelectedOptions ?? []).Distinct()]);
            rules.Add(revision);
            copy.ActivateRules(revision.Id);
        }

        if (original.ActivePdfDesignId is not null && await pdf.FindCurrentAsync(original.DefinitionId, ct) is { } design)
        {
            var revision = FormPdfDesignRevision.Seal(copy.DefinitionId, 1, design.DesignJson, userId, nowUtc);
            pdf.Add(revision);
            copy.ActivatePdfDesign(revision.Id);
        }

        if (original.ActiveSuggestionSetId is not null && await suggestions.FindCurrentAsync(original.DefinitionId, ct) is { } configuredSuggestions
            && FormSuggestionPolicy.ReadEditor(configuredSuggestions) is { } editor)
        {
            var snapshot = editor with { Source = editor.Source with { Name = copyName, HasPublishedVersion = false } };
            var revision = FormSuggestionSet.Seal(copy.DefinitionId, 1, configuredSuggestions.SuggestionsJson,
                FormSuggestionPolicy.SerializeEditor(snapshot), userId, nowUtc);
            suggestions.Add(revision, FormSuggestionPolicy.Read(configuredSuggestions));
            copy.ActivateSuggestions(revision.Id);
        }
    }

    /// <summary>
    /// «&lt;nombre&gt; (copia)» en la cultura del pedido; si no entra en <see cref="FormsTextLimits.FormName"/>, el nombre se corta con
    /// «…» sin partir un carácter de dos mitades.
    /// </summary>
    internal static string ProposeName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var template = FormsTexts.Get(NameKey);
        var proposed = Fill(template, name);
        if (proposed.Length <= FormsTextLimits.FormName) return proposed;

        var room = FormsTextLimits.FormName - (proposed.Length - name.Length) - FormOptionTitle.Ellipsis.Length;
        var head = TextNormalizer.Truncate(name, room)!.TrimEnd();
        return Fill(template, head + FormOptionTitle.Ellipsis);
    }

    // Sin string.Format: el texto no lleva números ni fechas, y el formato a mano solo va en DisplayFormatter.
    private static string Fill(string template, string name) => template.Replace("{0}", name, StringComparison.Ordinal);
}
