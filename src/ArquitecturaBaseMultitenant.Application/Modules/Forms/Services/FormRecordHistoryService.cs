using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordHistoryService(IFormRecordReader records, FormEntryAccessGuard access, IRequestValidator validator,
    IUserDisplayNameReader names, TimeProvider clock, ILogger<FormRecordHistoryService> logger) : IFormRecordHistoryService
{
    public Task<Result<PagedResult<FormRecordHistoryResponse>>> ListAsync(Guid formId, Guid recordId, FormRecordHistoryRequest request,
        bool own, CancellationToken ct) => OperationLog.RunAsync<PagedResult<FormRecordHistoryResponse>>(logger, clock, "ListFormRecordHistory", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            Guid? ownerId = null;
            if (own)
            {
                var member = await access.CheckMemberAsync(ct);
                if (member.IsFailure) return member.Error;
                ownerId = member.Value;
            }
            if (await records.ListHistoryAsync(formId, recordId, ownerId, request, ct) is not { } page) return FormRecordErrors.NotFound;
            Guid[] actors = [.. page.Items.Select(row => row.CorrectedByUserId).OfType<Guid>().Distinct()];
            var resolved = actors.Length == 0 ? new Dictionary<Guid, string>() : await names.FindAsync(actors, ct);
            return page.Map(row => new FormRecordHistoryResponse(row.Id, row.CorrectedAtUtc,
                row.CorrectedByUserId is { } actor ? resolved.GetValueOrDefault(actor) : null, row.Reason, row.Superseded));
        });
}
