using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Prepara las versiones disponibles para el destinatario sin enviar los adornos del canal al clasificador.</summary>
internal sealed class FormDocumentCandidateBuilder(IFormReader forms, FormStructuredResendPolicy recipients, FormOfferBuilder offers,
    FormIconAvailability? icons = null)
{
    private const int MaximumCandidates = StructuredFormOfferCandidate.MaxPerTurn;

    internal Task<bool> CanRecipientAnswerAsync(StructuredRecipient recipient, CancellationToken ct) => recipients.CanRecipientAnswerAsync(recipient, ct);

    internal async Task<FormDocumentCandidate?> FindAsync(Guid definitionId, StructuredRecipient recipient, CancellationToken ct)
    {
        if (!await recipients.CanRecipientAnswerAsync(recipient, ct)) return null;
        var rows = await forms.ListDocumentCandidateVersionsAsync(Audiences(recipient), null, 1, ct, definitionId);
        if (rows is not [var row] || !FormAvailabilityPolicy.IsAvailable(row.Version.VersionId, row.Version.DeactivatedAtUtc))
            return null;
        var version = FormStructuredVersionBuilder.ToStructuredVersion(row.Version);
        var rejected = await FindUnavailableChannelVersionsAsync([version], recipient, ct);
        return rejected.Contains(version.VersionId) ? null : ToCandidate(row, version);
    }

    internal async Task<IReadOnlyList<FormDocumentCandidate>> BuildAsync(StructuredRecipient recipient, CancellationToken ct)
    {
        if (!await recipients.CanRecipientAnswerAsync(recipient, ct)) return [];
        var audiences = Audiences(recipient);
        var candidates = new List<FormDocumentCandidate>(MaximumCandidates);
        FormOfferCandidateCursor? after = null;
        while (candidates.Count < MaximumCandidates)
        {
            var rows = await forms.ListDocumentCandidateVersionsAsync(audiences, after, MaximumCandidates, ct);
            if (rows.Count == 0) break;

            var available = rows.Where(row => FormAvailabilityPolicy.IsAvailable(row.Version.VersionId, row.Version.DeactivatedAtUtc)).ToArray();
            var versions = available.Select(row => FormStructuredVersionBuilder.ToStructuredVersion(row.Version)).ToArray();
            var rejected = await FindUnavailableChannelVersionsAsync(versions, recipient, ct);
            for (var i = 0; i < versions.Length && candidates.Count < MaximumCandidates; i++)
                if (!rejected.Contains(versions[i].VersionId) && ToCandidate(available[i], versions[i]) is { } candidate) candidates.Add(candidate);

            if (rows.Count < MaximumCandidates) break;
            var last = rows[^1].Version;
            after = new FormOfferCandidateCursor(last.Name, last.DefinitionId);
        }
        return candidates;
    }

    private static FormAudience[] Audiences(StructuredRecipient recipient) =>
        [recipient.Kind == StructuredRecipientKind.Contact ? FormAudience.Customers : FormAudience.Employees, FormAudience.Both];

    private async Task<IReadOnlySet<Guid>> FindUnavailableChannelVersionsAsync(IReadOnlyList<StructuredFormVersion> versions,
        StructuredRecipient recipient, CancellationToken ct)
    {
        var channelVersions = versions.Where(version => !version.AppOnly && !version.PublishedWithoutNumber).ToArray();
        var built = await offers.BuildManyAsync(channelVersions, recipient, ct: ct);
        var rejected = new HashSet<Guid>();
        for (var index = 0; index < channelVersions.Length; index++)
            if (built[index].Problems.Count != 0) rejected.Add(channelVersions[index].VersionId);
        return rejected;
    }

    private FormDocumentCandidate? ToCandidate(FormDocumentCandidateRow row, StructuredFormVersion version)
    {
        var fields = row.Reading.Fields.Where(field => !StructuredChatPrefillData.IsChatData(field.Data)).ToDictionary(field => field.FieldId);
        var questions = version.Questions.Where(question => fields.ContainsKey(question.FieldId))
            .Select(question => new StructuredDocumentQuestion(question.FieldId, question.Type, question.Label, fields[question.FieldId].Data)).ToArray();
        return questions.Length == 0 && row.Reading.AttachmentFieldId is null ? null
            : new(new(version.DefinitionId, version.VersionId, version.Name, row.Reading.Recognition, questions),
                row.Reading, row.Version.AppOnly, row.Version.PublishedWithoutNumber)
            {
                Icon = icons?.InWhatsApp == true ? row.Version.Icon : null,
            };
    }
}
