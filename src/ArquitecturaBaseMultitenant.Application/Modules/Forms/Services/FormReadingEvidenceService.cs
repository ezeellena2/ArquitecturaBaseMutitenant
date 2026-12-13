using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormReadingEvidenceService(IFormReader forms, IFormReadingEvidenceReader evidence,
    IFormAutoLoadHistoryReader history, IUserDisplayNameReader names, IRequestValidator validator,
    TimeProvider clock, ILogger<FormReadingEvidenceService> logger) : IFormReadingEvidenceService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const int RecentDays = 30;

    public Task<Result<FormReadingStatsResponse>> GetStatsAsync(Guid definitionId, CancellationToken ct) =>
        OperationLog.RunAsync<FormReadingStatsResponse>(logger, clock, "GetFormReadingStats", async () =>
        {
            if (await forms.FindAsync(definitionId, ct) is not { } form) return FormDefinitionErrors.NotFound;
            var active = form.ActiveVersion is { } version
                ? await forms.FindPublishedVersionAsync(definitionId, version.Id, ct) : null;
            var run = await ConfirmedRunAsync(active, ct);
            var counts = await evidence.ListFieldCountsAsync(definitionId, RecentSinceUtc(), ct);
            var draft = FormDraft.FromJson(form.DraftJson);
            IReadOnlyList<FormDraftQuestion> publishedQuestions = active is null ? [] : FormDraft.QuestionsFromJson(active.QuestionsJson);
            var labels = draft.Questions.Concat(publishedQuestions).DistinctBy(question => question.FieldId)
                .ToDictionary(question => question.FieldId, question => question.Label);
            var precision = counts.Where(row => labels.ContainsKey(row.FieldId)).Select(row =>
                new FormReadingPrecisionResponse(row.FieldId, labels[row.FieldId], row.Read, row.Confirmed, row.Corrected));
            return new FormReadingStatsResponse(run, [.. precision.OrderBy(row => row.FieldId)]);
        });

    public Task<Result<PagedResult<FormReadingExampleResponse>>> ListExamplesAsync(Guid definitionId, FormReadingExamplesRequest request,
        CancellationToken ct) => OperationLog.RunAsync<PagedResult<FormReadingExampleResponse>>(logger, clock, "ListFormReadingExamples", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (!await forms.ExistsAsync(definitionId, ct)) return FormDefinitionErrors.NotFound;
            var page = await evidence.ReadExamplesAsync(definitionId, RecentSinceUtc(), request, ct);
            var actors = page.Items.Select(row => row.CorrectedByUserId).Distinct().ToArray();
            var resolved = actors.Length == 0 ? new Dictionary<Guid, string>() : await names.FindAsync(actors, ct);
            return page.Map(row => new FormReadingExampleResponse(row.DocumentId, row.FieldId, ToValue(row.Proposed),
                ToValue(row.Confirmed), resolved.GetValueOrDefault(row.CorrectedByUserId), row.CorrectedAtUtc));
        });

    private async Task<int> ConfirmedRunAsync(FormStoredPublishedVersionRow? active, CancellationToken ct)
    {
        if (active is null || FormReading.Read(active.ReadingJson) is not { Fields.Count: > 0 } reading) return 0;
        var corrections = await history.LatestManualCorrectionsAsync(active.DefinitionId, active.VersionId,
            [.. reading.Fields.Select(field => field.FieldId)], FormAutoLoadPolicy.RequiredCleanConfirmations, ct);
        return corrections.TakeWhile(corrected => !corrected).Count();
    }

    private DateTime RecentSinceUtc() => clock.GetUtcNow().UtcDateTime.AddDays(-RecentDays);

    private static FormRecordValueResponse? ToValue(string? serialized) => serialized is null ? null
        : FormDocumentValueResponseBuilder.FromCapture(JsonSerializer.Deserialize<StructuredCapturedValue>(serialized, Json));
}
