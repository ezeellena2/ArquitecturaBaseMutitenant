using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormRuleQuestionsResolver
{
    internal static async Task<IReadOnlyList<FormDraftQuestion>> ReadAsync(IFormReader forms, FormStoredDetailRow form, CancellationToken ct) =>
        form.ActiveVersion is { } active && await forms.FindPublishedVersionAsync(form.Id, active.Id, ct) is { } snapshot
            ? FormDraft.QuestionsFromJson(snapshot.QuestionsJson) : FormDraft.FromJson(form.DraftJson).Questions;
}
