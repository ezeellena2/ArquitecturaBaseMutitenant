using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentChoiceWriter(ITenantContext tenant, IFormDocumentRepository documents, FormDocumentReadingPolicy reading,
    FormDocumentTopicWriter topics, IMessageQueue queue, FormDocumentNoticeIssuer liveNotices, TimeProvider clock,
    ILogger<FormDocumentChoiceWriter> logger) : IStructuredDocumentChoiceSink
{
    public Task ChooseAsync(StructuredDocumentSelection selection, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ChooseFormDocument", () => ChooseCoreAsync(selection, ct));

    private async Task<Result> ChooseCoreAsync(StructuredDocumentSelection selection, CancellationToken ct)
    {
        if (tenant.TenantKind != TenantKind.Business || await documents.GetForUpdateAsync(selection.DocumentId, ct) is not { } document
            || !Matches(document, selection) || FormDocumentReadingWriter.ReadClassification(document.Read) is not { ChoiceVersions: { } versions } read)
            return Result.Success();
        var origin = new StructuredDocumentOrigin(selection.ChannelId, selection.ConversationId, document.SourceMessageId, document.FileId,
            selection.CompanyId, selection.Sender);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var limits = await reading.EffectiveLimitsAsync(ct);
        if (!document.CanResolveReadingChoice(nowUtc, limits) || !await reading.CanReadOriginAsync(origin, ct)) return Result.Success();
        if (selection.Position == 0 && document.DeclineReadingOptions(nowUtc, limits))
        {
            await topics.RecordAsync(document.Id, origin, read.Topic, nowUtc, ct);
            liveNotices.Add();
        }
        else if (document.CandidateDefinitionIds is { } offered && selection.Position > 0 && selection.Position <= offered.Length)
            await SelectAsync(document, origin, offered[selection.Position - 1], versions, limits, nowUtc, ct);
        return Result.Success();
    }

    private async Task SelectAsync(FormDocument document, StructuredDocumentOrigin origin, Guid definition,
        IReadOnlyDictionary<Guid, Guid> versions, FormDocumentLimits limits, DateTime nowUtc, CancellationToken ct)
    {
        if (!versions.TryGetValue(definition, out var versionId) ||
            await reading.FindCandidateAsync(definition, origin.Sender, ct) is not { AppOnly: false, PublishedWithoutNumber: false } current ||
            current.Model.VersionId != versionId || document.ChooseReadingOption(definition, versionId, nowUtc, limits) is not { } operation)
            return;
        await queue.SendAsync(new ExtractFormDocument(tenant.RequiredTenantId, document.Id, origin.ChannelId, operation), ct);
        liveNotices.Add();
    }

    private static bool Matches(FormDocument document, StructuredDocumentSelection selection) =>
        document.ConversationId == selection.ConversationId && document.CompanyId == selection.CompanyId
        && document.SenderUserId == selection.Sender.UserId && document.SenderContactId == selection.Sender.ContactId;
}
