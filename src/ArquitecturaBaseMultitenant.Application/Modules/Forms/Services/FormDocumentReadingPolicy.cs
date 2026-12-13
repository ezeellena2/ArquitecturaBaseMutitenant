using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed record FormDocumentReadingWork(FormDocumentWorkRow Document, StructuredDocumentOrigin Origin, string TimeZoneId,
    FormDocumentLimits Limits, IReadOnlyList<FormDocumentCandidate> Candidates);

internal sealed class FormDocumentReadingPolicy(ITenantContext tenant, IPlatformTenantFeatureAvailability features,
    IFormDocumentRepository documents, FormDocumentCandidateBuilder candidates, ITenantSettingsReader organization, FormSettingsResolver settings,
    IStructuredDocumentOriginGuard source, ITenantReader organizations)
{
    internal bool Owns(Guid? organizationId) => organizationId is not null && tenant.TenantKind == TenantKind.Business && tenant.TenantId == organizationId;

    internal Task<bool> FormModuleEnabledAsync(CancellationToken ct) =>
        features.IsBusinessModuleEnabledAsync(tenant.RequiredTenantId, "forms", ct);

    internal async Task<bool> CanReadAsync(CancellationToken ct) =>
        await organizations.FindByIdAsync(tenant.RequiredTenantId, ct) is { Kind: TenantKind.Business, Status: TenantStatus.Active }
        && await FormModuleEnabledAsync(ct)
        && await features.IsBusinessModuleEnabledAsync(tenant.RequiredTenantId, "assistant", ct);

    internal async Task<bool> CanReadOriginAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
        await CanReadAsync(ct) && await source.IsCurrentAsync(origin, ct);

    internal async Task<bool> CanInvokeProviderAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
        await CanReadOriginAsync(origin, ct) && await candidates.CanRecipientAnswerAsync(origin.Sender, ct);

    private async Task<bool> CanReadReclassificationAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
        await CanReadAsync(ct) &&
        await source.FindCaptureChannelAsync(origin.ConversationId, origin.CompanyId, origin.Sender, ct) == origin.ChannelId;

    internal async Task<IReadOnlyList<FormDocumentCandidate>> FindCandidatesAsync(StructuredRecipient sender, CancellationToken ct) =>
        await CanReadAsync(ct)
            ? await candidates.BuildAsync(sender, ct) : [];

    internal Task<FormDocumentCandidate?> FindCandidateAsync(Guid formId, StructuredRecipient sender, CancellationToken ct) =>
        candidates.FindAsync(formId, sender, ct);

    internal Task<FormDocumentLimits> EffectiveLimitsAsync(CancellationToken ct) => settings.EffectiveDocumentLimitsAsync(ct);

    internal async Task<bool> IsCurrentReclassificationAsync(ExtractFormDocument job, FormDocumentReadingWork work, DateTime nowUtc, CancellationToken ct)
    {
        if (job.TargetDefinitionId is not { } definition || !await CanReadReclassificationAsync(work.Origin, ct)) return false;
        if (job.FromPublishedAuthoring && !await source.IsCurrentAsync(work.Origin, ct)) return false;
        var current = await documents.FindWorkAsync(job.DocumentId, ct);
        if (current is null || current.ExtractionOperationId != job.OperationId ||
            !FormDocument.CanReclassify(current.State, current.LastChangedAtUtc, nowUtc, await EffectiveLimitsAsync(ct))) return false;
        return await FindCandidateAsync(definition, work.Origin.Sender, ct) is { } candidate && candidate.Model.VersionId == job.TargetVersionId;
    }

    internal async Task<StructuredDocumentOrigin?> FindReclassificationOriginAsync(FormDocument document, CancellationToken ct)
    {
        if (!await CanReadAsync(ct) || Sender(document.SenderUserId, document.SenderContactId) is not { } sender ||
            await source.FindCaptureChannelAsync(document.ConversationId, document.CompanyId, sender, ct) is not { } channel) return null;
        return new(channel, document.ConversationId, document.SourceMessageId, document.FileId, document.CompanyId, sender);
    }

    internal async Task<FormDocumentReadingWork?> PrepareAsync(Guid documentId, Guid channelId, CancellationToken ct,
        Guid? targetDefinitionId = null)
    {
        if (await documents.FindWorkAsync(documentId, ct) is not { } document ||
            (targetDefinitionId is null && document.State != FormDocumentState.Received) ||
            (targetDefinitionId is not null && !FormDocument.CanBeReclassified(document.State)) ||
            Sender(document.SenderUserId, document.SenderContactId) is not { } sender ||
            await organization.FindCurrentAsync(ct) is not { } current) return null;
        var origin = new StructuredDocumentOrigin(channelId, document.ConversationId, document.SourceMessageId, document.FileId, document.CompanyId, sender);
        var sourceCurrent = targetDefinitionId is null ? await CanReadOriginAsync(origin, ct)
            : await CanReadReclassificationAsync(origin, ct);
        if (!sourceCurrent) return null;
        IReadOnlyList<FormDocumentCandidate> available = targetDefinitionId is { } id
            ? await FindCandidateAsync(id, sender, ct) is { } candidate ? [candidate] : []
            : await candidates.BuildAsync(sender, ct);
        return available.Count == 0 ? null : new(document, origin, current.DefaultTimeZoneId, await EffectiveLimitsAsync(ct), available);
    }

    private static StructuredRecipient? Sender(Guid? user, Guid? contact) => user is { } userId
        ? StructuredRecipient.Member(userId) : contact is { } contactId ? StructuredRecipient.Contact(contactId) : null;
}
