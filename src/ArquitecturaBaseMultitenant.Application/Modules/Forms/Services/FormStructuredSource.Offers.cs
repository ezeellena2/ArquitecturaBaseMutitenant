using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed partial class FormStructuredSource
{
    private const int MaximumCandidates = StructuredFormOfferCandidate.MaxPerTurn;

    public async Task<IReadOnlyList<Guid>> ListAvailableSuggestionVersionsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
        versionIds.Count != 0 && await resend.IsAvailableAsync(ct) ? await forms.ListAvailableSuggestionVersionsAsync(versionIds, ct) : [];

    public async Task<bool> HasReplacementSuggestionVersionAsync(Guid definitionId, Guid versionId, StructuredRecipientKind recipientKind,
        CancellationToken ct) => await resend.IsAvailableAsync(ct) &&
        await forms.ExistsReplacementSuggestionVersionAsync(definitionId, versionId, AudiencesFor(recipientKind), ct);

    public async Task<PagedResult<StructuredOfferFormOption>> ListOfferFormOptionsAsync(PagedRequest page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!await resend.IsAvailableAsync(ct)) return PagedResult.Empty<StructuredOfferFormOption>(page);

        var options = await forms.ListOfferFormOptionsAsync(page, ct);
        return options.Map(row => new StructuredOfferFormOption(row.Id, row.Name, FormStructuredVersionBuilder.MapAudience(row.Audience)));
    }

    public async Task<IReadOnlyList<StructuredFormOfferCandidate>> ListOfferCandidatesAsync(StructuredRecipient recipient,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        if (!await resend.CanRecipientAnswerAsync(recipient, ct)) return [];
        var culture = recipient.UserId is { } userId ? await cultures.FindByUserIdAsync(userId, ct) : null;
        return await OfferCandidatesAsync(AudiencesFor(recipient.Kind), recipient, culture, ct);
    }

    public async Task<IReadOnlyList<StructuredFormOfferCandidate>> ListPreviewOfferCandidatesAsync(StructuredConversationInbox inbox,
        CancellationToken ct)
    {
        if (!await resend.IsAvailableAsync(ct)) return [];
        var kind = inbox == StructuredConversationInbox.Customers ? StructuredRecipientKind.Contact : StructuredRecipientKind.Member;
        return await OfferCandidatesAsync(AudiencesFor(kind), recipient: null, culture: null, ct);
    }

    private async Task<IReadOnlyList<StructuredFormOfferCandidate>> OfferCandidatesAsync(IReadOnlyCollection<FormAudience> audiences,
        StructuredRecipient? recipient, string? culture, CancellationToken ct)
    {
        var candidates = new List<StructuredFormOfferCandidate>(MaximumCandidates);
        FormOfferCandidateCursor? after = null;
        while (candidates.Count < MaximumCandidates)
        {
            var batch = await forms.ListOfferCandidateVersionsAsync(audiences, after, MaximumCandidates, ct);
            if (batch.Count == 0) break;

            var available = batch.Where(row => FormAvailabilityPolicy.IsAvailable(row.VersionId, row.DeactivatedAtUtc)).ToArray();
            var versions = available.Select(FormStructuredVersionBuilder.ToStructuredVersion).ToArray();
            var chosen = recipient is null
                ? await offers.BuildAnonymousBatchAsync(versions, ct)
                : await offers.BuildManyAsync(versions, recipient, culture, ct);
            for (var i = 0; i < versions.Length && candidates.Count < MaximumCandidates; i++)
            {
                if (chosen[i].Problems.Count != 0) continue;
                var version = versions[i];
                if (recipient is null && version.Questions.Any(question => question.Filters?.Any(filter =>
                    filter.RecipientAttributeId is not null || filter.SourceFieldId is not null) == true)) continue;

                candidates.Add(new StructuredFormOfferCandidate(version.DefinitionId, version.VersionId, version.Name, available[i].OfferWhen,
                    [.. version.Questions.Select(question =>
                        new StructuredOfferQuestion(question.FieldId, question.Label, question.Type, question.Required))]));
            }
            if (batch.Count < MaximumCandidates) break;
            var last = batch[^1];
            after = new FormOfferCandidateCursor(last.Name, last.DefinitionId);
        }
        return candidates;
    }
}
