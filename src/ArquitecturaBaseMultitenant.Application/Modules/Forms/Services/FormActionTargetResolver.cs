using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Busca destinos de carpetas y emojis entre los recursos visibles, sin elegir entre nombres ambiguos.</summary>
internal static class FormActionTargetResolver
{
    internal static Result<PagedResult<AssistantActionChoiceRow>> UnknownChoice(AssistantActionChoiceRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode);
    }

    internal static Task<Result<IReadOnlyList<AssistantActionField>>> NoTargetFieldsAsync() =>
        Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));

    internal static async Task<Result<FormStoredDetailRow>> FindFormTargetAsync(IFormReader forms,
        AssistantActionDraft draft, CancellationToken ct)
    {
        if (TargetIdOf(draft) is not { } id)
        {
            var chosen = ChooseTarget(await ListSimilarFormsAsync(forms, draft.Target, ct), row => [row.Name], draft.Target,
                FormDefinitionErrors.NotFound, FormDefinitionErrors.Ambiguous);
            if (chosen.IsFailure) return chosen.Error;
            id = chosen.Value.Id;
        }

        return await forms.FindAsync(id, ct) is { } stored ? stored : FormDefinitionErrors.NotFound;
    }

    internal static async Task<Result<FormCatalogStoredRow>> FindCatalogTargetAsync(IFormCatalogReader catalogs,
        AssistantActionDraft draft, CancellationToken ct)
    {
        if (TargetIdOf(draft) is not { } id)
        {
            if (!AssistantActionInputs.IsWritten(draft.Target)) return FormCatalogErrors.NotFound;
            var page = await catalogs.ListAsync(new ListFormCatalogsRequest
            {
                Page = 1,
                PageSize = AssistantActionLimits.Candidates,
                Search = AssistantActionInputs.SearchOf(draft.Target),
            }, contactsChannelAvailable: true, ct);
            var chosen = ChooseTarget(page.Items, row => [row.Name], draft.Target, FormCatalogErrors.NotFound, FormCatalogErrors.Ambiguous);
            if (chosen.IsFailure) return chosen.Error;
            id = chosen.Value.Id;
        }

        return await catalogs.FindAsync(id, ct) is { } stored ? stored : FormCatalogErrors.NotFound;
    }

    // MCP manda el identificador aparte. En el chat, el modelo puede escribir el que leyó en un listado.
    internal static Guid? TargetIdOf(AssistantActionDraft draft) => draft.TargetId ?? ReadId(draft.Target);

    internal static Guid? ReadId(string? text) => Guid.TryParseExact(text?.Trim(), "D", out var id) && id != Guid.Empty ? id : null;

    // Un solo nombre igual o, si no hay ninguno igual, un solo parecido. Entre varios no se elige: el modelo pregunta cuál.
    internal static Result<T> ChooseTarget<T>(IReadOnlyList<T> candidates, Func<T, IEnumerable<string>> names, string? text,
        Error notFound, Error ambiguous)
    {
        if (!AssistantActionInputs.IsWritten(text)) return notFound;
        var chosen = candidates.Where(item => names(item).Any(name => AssistantActionInputs.Same(name, text))).ToArray();
        if (chosen.Length == 0) chosen = [.. candidates.Where(item => names(item).Any(name => AssistantActionInputs.Contains(name, text)))];
        if (chosen.Length == 1) return chosen[0];
        return chosen.Length == 0 ? notFound : ambiguous;
    }

    internal static async Task<IReadOnlyList<FormSummaryResponse>> ListSimilarFormsAsync(IFormReader forms, string? text,
        CancellationToken ct) =>
        !AssistantActionInputs.IsWritten(text) ? [] : (await forms.ListAsync(new ListFormsRequest
        {
            Page = 1,
            PageSize = AssistantActionLimits.Candidates,
            Search = AssistantActionInputs.SearchOf(text),
        }, ct)).Items;
}
