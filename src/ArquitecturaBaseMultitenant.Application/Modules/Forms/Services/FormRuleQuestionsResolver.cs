using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormRuleQuestionsResolver
{
    internal sealed record QuestionSet(IReadOnlyList<FormDraftQuestion> Questions, bool AppOnly);

    internal static async Task<IReadOnlyList<FormDraftQuestion>> ReadAsync(IFormReader forms, FormStoredDetailRow form, CancellationToken ct) =>
        (await ReadSetAsync(forms, form, ct)).Questions;

    internal static async Task<QuestionSet> ReadSetAsync(IFormReader forms, FormStoredDetailRow form, CancellationToken ct)
    {
        if (form.ActiveVersion is { } active && await forms.FindPublishedVersionAsync(form.Id, active.Id, ct) is { } snapshot)
            return new(FormDraft.QuestionsFromJson(snapshot.QuestionsJson), snapshot.AppOnly);
        var draft = FormDraft.FromJson(form.DraftJson);
        return new(draft.Questions, draft.AppOnly);
    }
}
