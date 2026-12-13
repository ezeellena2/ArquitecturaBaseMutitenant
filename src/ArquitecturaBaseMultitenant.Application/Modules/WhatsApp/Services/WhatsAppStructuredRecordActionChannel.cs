using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppStructuredRecordActionChannel(ITenantContext tenant, IWhatsAppModuleState module, IWhatsAppFormActionReader reader,
    IWhatsAppTemplateReader templates, WhatsAppFormActionTargetResolver targets, WhatsAppFormActionNoticeIssuer issuer,
    IAccountCultureReader cultures, WhatsAppDocumentOfferIssuer documentOffers) : IStructuredRecordActionChannel
{
    public async Task<PagedResult<StructuredActionTemplate>> ListTemplatesAsync(PagedRequest page, CancellationToken ct) =>
        !await EnabledAsync(ct) ? PagedResult.Empty<StructuredActionTemplate>(page)
            : (await templates.ListApprovedAsync(false, null, WhatsAppFormActionPayloadBuilder.Categories, false, page, ct,
                includeDocumentHeaders: true)).Map(ToOption);

    public async Task<IReadOnlyList<StructuredActionTemplate>> ListTemplatesByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        !await EnabledAsync(ct) ? [] : [.. (await templates.ListOrganizationByIdsAsync(ids, ct))
            .Where(row => row.Status == WhatsAppTemplateStatus.Approved && WhatsAppFormActionPayloadBuilder.Categories.Contains(row.Category)).Select(ToOption)];

    public async Task<StructuredActionReach> GetReachAsync(StructuredRecipient recipient, CancellationToken ct)
    {
        if (!await EnabledAsync(ct) || await reader.FindChatAsync(recipient, ct) is not { } chat
            || !await targets.MatchesAsync(chat, recipient, ct)) return new(false, null);
        var culture = chat.Inbox == WhatsAppInbox.Customers && await targets.VerifiedAccountAsync(chat.WaId, ct) is { } account
            ? await cultures.FindByUserIdAsync(account, ct) : null;
        return new(true, chat.WindowOpenUntilUtc, culture);
    }

    public async Task<IReadOnlyList<StructuredActionState>> ReadStatesAsync(IReadOnlyCollection<Guid> keys, CancellationToken ct) =>
        [.. (await reader.ListStatesAsync(keys, ct)).Select(row => row.ToStructuredState())];

    public async Task<StructuredActionReach> LockDocumentOriginAsync(StructuredDocumentOrigin origin, CancellationToken ct)
    {
        if (!await EnabledAsync(ct) || await issuer.LockDocumentOriginAsync(origin, ct) is not { } chat) return new(false, null);
        var culture = chat.Inbox == WhatsAppInbox.Customers && await targets.VerifiedAccountAsync(chat.WaId, ct) is { } account
            ? await cultures.FindByUserIdAsync(account, ct) : null;
        return new(true, chat.WindowOpenUntilUtc, culture);
    }

    public async Task<Result<StructuredActionReceipt>> SendAsync(StructuredActionMessage message, CancellationToken ct) =>
        await EnabledAsync(ct) ? await issuer.IssueAsync(message, tenant.RequiredTenantId, ct) : StructuredActionErrors.NoConversation;

    public async Task<bool> LockDocumentOfferAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
        await EnabledAsync(ct) && await documentOffers.LockAsync(origin, ct);

    public Task<bool> HasDocumentOfferAsync(Guid conversationId, Guid documentId, CancellationToken ct) =>
        documentOffers.HasOfferAsync(conversationId, documentId, ct);

    public Task<Result> OfferDocumentAsync(StructuredDocumentOffer offer, CancellationToken ct) =>
        documentOffers.IssueAsync(offer, ct);

    private Task<bool> EnabledAsync(CancellationToken ct) => tenant.TenantId is { } organization
        ? module.IsEnabledAsync(organization, ct) : Task.FromResult(false);

    private static StructuredActionTemplate ToOption(WhatsAppTemplateRow row) => new(row.Id, row.Name, row.Language,
        row.HeaderFormat == WhatsAppTemplateHeaderFormat.Document, [.. row.Variables.Select(variable => variable.Label)]);
}
