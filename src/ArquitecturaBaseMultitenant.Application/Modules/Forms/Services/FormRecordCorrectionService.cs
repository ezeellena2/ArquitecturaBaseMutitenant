using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed partial class FormRecordCorrectionService(FormRecordCorrectionResolver resolver, FormRecordCorrectionBuilder builder,
    FormEntryOptionsResolver options, FormRecordCorrectionWriter writer, FormRecordFileWriter files, IIdempotentRequestContext requestContext,
    IDurableIdempotencyWriter idempotency, IUnitOfWork unitOfWork, IRequestValidator validator, TimeProvider clock,
    ILogger<FormRecordCorrectionService> logger) : IFormRecordCorrectionService
{
    public Task<Result<FormRecordCorrectionResponse>> GetAsync(Guid formId, Guid recordId, bool own, CancellationToken ct) =>
        OperationLog.RunAsync<FormRecordCorrectionResponse>(logger, clock, "ReadFormRecordCorrection", async () =>
        {
            var target = await resolver.ResolveAsync(formId, recordId, own, ct);
            return target.IsSuccess ? await builder.DescribeAsync(target.Value, ct) : target.Error;
        });

    public Task<Result<PagedResult<FormEntryOptionResponse>>> ListOptionsAsync(Guid formId, Guid recordId, Guid fieldId,
        FormEntryOptionsRequest request, bool own, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<FormEntryOptionResponse>>(logger, clock, "ListFormRecordCorrectionOptions", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var target = await resolver.ResolveAsync(formId, recordId, own, ct);
            return target.IsSuccess ? await options.ListAsync(target.Value.Published, fieldId, target.Value.Respondent, request, ct) : target.Error;
        });

    public Task<Result<IdempotentReplayResponse<FormRecordCorrectedResponse>>> CorrectAsync(Guid formId, Guid recordId,
        FormRecordCorrectionRequest request, bool own, CancellationToken ct) =>
        OperationLog.RunAsync<IdempotentReplayResponse<FormRecordCorrectedResponse>>(logger, clock, "CorrectFormRecord",
            () => CorrectCoreAsync(formId, recordId, request, own, ct));
}
