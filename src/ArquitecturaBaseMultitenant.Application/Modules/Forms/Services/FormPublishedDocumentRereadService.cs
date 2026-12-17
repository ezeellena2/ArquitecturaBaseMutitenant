using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormPublishedDocumentRereadService(IFormPublishedDocumentRereadReader published, IFormDocumentRepository documents,
    FormDocumentReadingPolicy reading, IPermissionService permissions, IStructuredInboxAccess inboxes, FormDocumentQuotaGuard quotas,
    IMessageQueue queue, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<FormPublishedDocumentRereadService> logger)
    : IFormPublishedDocumentRereadService
{
    private const int BatchSize = 32;

    public Task<Result> ConsumeAsync(PreparePublishedFormDocumentRereads message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "PreparePublishedFormDocumentRereads", async () =>
        {
            if (!reading.Owns(message.TenantId) || message.DefinitionId == Guid.Empty || message.VersionId == Guid.Empty
                || !await reading.CanReadAsync(ct)) return Result.Success();
            return await unitOfWork.ExecuteInTransactionAsync(token => message.DocumentId is { } documentId
                ? PlanOneAsync(message, documentId, token) : PlanPageAsync(message, token), CommitPolicy.OnSuccess, ct);
        });

    public Task<bool> IsAuthorizedAsync(ExtractFormDocument message, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "AuthorizePublishedFormDocumentReread", async () =>
            reading.Owns(message.TenantId) && await documents.FindSnapshotAsync(message.DocumentId, ct) is { } document
            && Matches(message, document) && await FindAuthorizedAuthorAsync(document, ct) is not null);

    public Task<Result<bool>> ReserveAsync(ExtractFormDocument message, string organizationTimeZone, CancellationToken ct) =>
        OperationLog.RunAsync<bool>(logger, clock, "ReservePublishedFormDocumentReread", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async token =>
            {
                if (!reading.Owns(message.TenantId) || message.TargetDefinitionId is not { } definition
                    || message.TargetVersionId is not { } version || await documents.GetForUpdateAsync(message.DocumentId, token) is not { } document
                    || !Matches(message, document) || await FindAuthorizedAuthorAsync(document, token) is not { } owner) return false;

                var limits = await reading.EffectiveLimitsAsync(token);
                var next = await quotas.RetryRereadAtAsync(owner, organizationTimeZone, limits.RereadsPerPersonPerDay, token);
                if (next is null) return true;
                if (document.DeferPublishedReread(message.OperationId, definition))
                {
                    var retry = new PreparePublishedFormDocumentRereads(message.TenantId, definition, version, DocumentId: document.Id);
                    var delay = next.Value - clock.GetUtcNow().UtcDateTime;
                    if (delay <= TimeSpan.Zero) await queue.SendAsync(retry, token);
                    else await queue.SendAsync(retry, delay, token);
                }
                return false;
            }, CommitPolicy.OnSuccess, ct));

    private async Task<Result> PlanPageAsync(PreparePublishedFormDocumentRereads message, CancellationToken ct)
    {
        var ids = await published.ListPendingAsync(message.DefinitionId, message.After, BatchSize, ct);
        foreach (var id in ids)
            await queue.SendAsync(message with { After = null, DocumentId = id }, ct);
        if (ids.Count == BatchSize)
            await queue.SendAsync(message with { After = ids[^1] }, ct);
        return Result.Success();
    }

    private async Task<Result> PlanOneAsync(PreparePublishedFormDocumentRereads message, Guid documentId, CancellationToken ct)
    {
        if (await documents.GetForUpdateAsync(documentId, ct) is not { } document || document.BuiltDefinitionId != message.DefinitionId
            || document.ExtractionOperationId is not null || await FindAuthorizedAuthorAsync(document, ct) is null
            || await reading.FindReclassificationOriginAsync(document, ct) is not { } origin
            || !await reading.CanReadOriginAsync(origin, ct)
            || await reading.FindCandidateAsync(message.DefinitionId, origin.Sender, ct) is not { } candidate
            || candidate.Model.VersionId != message.VersionId) return Result.Success();
        var limits = await reading.EffectiveLimitsAsync(ct);
        var started = document.PlanPublishedReread(message.DefinitionId, message.VersionId, clock.GetUtcNow().UtcDateTime, limits);
        if (started.IsFailure) return Result.Success();
        await queue.SendAsync(new ExtractFormDocument(message.TenantId, documentId, origin.ChannelId, started.Value)
        {
            TargetDefinitionId = message.DefinitionId,
            TargetVersionId = message.VersionId,
            FromPublishedAuthoring = true,
        }, ct);
        return Result.Success();
    }

    private async Task<Guid?> FindAuthorizedAuthorAsync(FormDocument document, CancellationToken ct)
    {
        var proposal = FormAuthoringJson.Read<FormDocumentAuthoringProposal>(document.AuthoringProposal);
        if (proposal?.Proposal is not { RequestedByUserId: { } author } || author == Guid.Empty
            || !await permissions.HasPermissionAsync(author, Permissions.Forms.Manage, ct)) return null;
        var canRead = document.CompanyId is { } company
            ? await permissions.HasCompanyRequirementAsync(author, company, Permissions.Forms.RecordsRead, Permissions.Forms.RecordsRead, ct)
            : await permissions.HasPermissionAsync(author, Permissions.Forms.RecordsRead, ct);
        var inbox = document.Inbox == FormDocumentInbox.Internal ? StructuredConversationInbox.Internal : StructuredConversationInbox.Customers;
        return canRead && await inboxes.CanAttendAsync(author, inbox, ct) ? author : null;
    }

    private static bool Matches(ExtractFormDocument message, FormDocument document) => message.FromPublishedAuthoring
        && message.TargetDefinitionId is { } definition && document.BuiltDefinitionId == definition
        && document is { State: FormDocumentState.Unclassified, ExtractionOperationId: { } operation } && operation == message.OperationId;
}
