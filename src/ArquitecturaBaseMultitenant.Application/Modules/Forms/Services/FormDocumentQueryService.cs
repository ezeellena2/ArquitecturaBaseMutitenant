using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentQueryService(IFormDocumentReader reader, IRequestValidator validator,
    FormRecordQueryResolver records, FormRecordFiltersPolicy filters, IStructuredContactSource contacts,
    IStructuredInboxAccess access, FormDocumentDetailBuilder detail, FormSettingsResolver settings, TimeProvider clock,
    ILogger<FormDocumentQueryService> logger)
    : IFormDocumentQueryService
{
    public Task<Result<PagedResult<FormDocumentRowResponse>>> SearchAsync(FormDocumentSearchRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<FormDocumentRowResponse>>(logger, clock, "FormDocumentsSearch", async () =>
        {
            var query = await DecideAsync(request, ct);
            if (query.IsFailure) return query.Error;
            var page = await reader.SearchAsync(query.Value, ct);
            var customers = page.Items.Any(row => row.Inbox == FormDocumentInbox.Customers)
                && await access.CanAttendAsync(StructuredConversationInbox.Customers, ct);
            var internalInbox = page.Items.Any(row => row.Inbox == FormDocumentInbox.Internal)
                && await access.CanAttendAsync(StructuredConversationInbox.Internal, ct);
            var limits = await settings.EffectiveDocumentLimitsAsync(ct);
            return page.Map(row => ToResponse(row, row.Inbox == FormDocumentInbox.Customers ? customers : internalInbox, limits));
        });

    public Task<Result<FormDocumentFacetsResponse>> CountAsync(FormDocumentSearchRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<FormDocumentFacetsResponse>(logger, clock, "FormDocumentsCount", async () =>
        {
            var query = await DecideAsync(request, ct);
            return query.IsFailure ? query.Error : await reader.CountAsync(query.Value, ct);
        });

    public Task<Result<PagedResult<FormDocumentSenderOptionResponse>>> ListSendersAsync(FormDocumentSenderOptionsRequest request,
        CancellationToken ct) => OperationLog.RunAsync<PagedResult<FormDocumentSenderOptionResponse>>(logger, clock,
        "FormDocumentsListSenders", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return await reader.ListSendersAsync(request, await contacts.IsAvailableAsync(ct), ct);
        });

    public Task<Result<FormDocumentDetailResponse>> FindAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<FormDocumentDetailResponse>(logger, clock, "FindFormDocument", async () =>
        {
            var names = await contacts.IsAvailableAsync(ct);
            if (await reader.FindAsync(id, names, ct) is not { } row) return FormDocumentErrors.NotFound;
            var inbox = row.Row.Inbox == FormDocumentInbox.Customers ? StructuredConversationInbox.Customers : StructuredConversationInbox.Internal;
            var canReview = await access.CanAttendAsync(inbox, ct);
            var limits = await settings.EffectiveDocumentLimitsAsync(ct);
            return await detail.BuildAsync(row, ToResponse(row.Row, canReview, limits), ct);
        });

    public Task<Result<Guid>> FindFileIdAsync(Guid id, CancellationToken ct) => OperationLog.RunAsync<Guid>(logger, clock,
        "FindFormDocumentFile", async () => await reader.FindFileIdAsync(id, ct) is { } fileId ? fileId : FormDocumentErrors.NotFound);

    private async Task<Result<FormDocumentQuery>> DecideAsync(FormDocumentSearchRequest request, CancellationToken ct)
    {
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        var companies = FormRecordFiltersPolicy.DecideCompanies(request.Companies);
        if (companies.IsFailure) return companies.Error;
        var senders = FormRecordFiltersPolicy.DecideRespondents(request.Senders, "senders");
        if (senders.IsFailure) return senders.Error;
        var zone = await records.ViewerTimeZoneAsync(request.Received?.Preset is not null, ct);
        if (zone.IsFailure) return zone.Error;
        var received = filters.DecideReceived(request.Received, zone.Value);
        if (received.IsFailure) return received.Error;
        return new FormDocumentQuery(request, [.. senders.Value.Members], [.. senders.Value.Contacts],
            received.Value.FromUtc, received.Value.ToUtc, [.. companies.Value.Ids], companies.Value.WithoutCompany,
            await contacts.IsAvailableAsync(ct));
    }

    private static FormDocumentRowResponse ToResponse(FormDocumentListRow row, bool canReview, FormDocumentLimits limits)
    {
        var record = row.RecordId is { } id && row.RecordDefinitionId is { } definition && row.RecordPrefix is { } prefix
            && row.RecordNumber is { } number && row.RecordSubmittedAtUtc is { } submitted
            ? new FormDocumentRecordResponse(definition, id, FormRecord.FormatDisplayNumber(prefix, number), submitted)
            : null;
        var company = row.CompanyId is { } companyId && row.CompanyName is { } name
            ? new FormRecordCompanyResponse(companyId, name)
            : null;
        var days = FormDocumentLimits.Defaults;
        var deleteAt = row.DeleteAtUtc?.AddDays(limits.DiscardedRetentionDays - days.DiscardedRetentionDays);
        var expiresAt = row.ExpiresAtUtc?.AddDays(limits.ProposedExpiryDays - days.ProposedExpiryDays);
        return new FormDocumentRowResponse(row.Id, row.FileName, row.MediaType, row.FormName,
            new(row.SenderKind, row.SenderId, row.SenderName), row.ReceivedAtUtc, row.State,
            FormDocumentDetailBuilder.Summary(row.ReviewedValues ?? row.Proposed), record, deleteAt, expiresAt, company,
            row.UnreadReason, row.DiscardReason, row.DiscardReason == FormDocumentDiscardReason.Expired ? row.DiscardedExpiryDays : null,
            canReview, row.Version);
    }
}
