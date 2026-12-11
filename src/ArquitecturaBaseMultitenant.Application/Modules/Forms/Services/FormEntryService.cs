using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Lee la versión publicada de un formulario que el miembro de la sesión puede completar en la app.</summary>
internal sealed class FormEntryService(FormEntryAccessGuard access, FormEntryOptionsResolver options, IRequestValidator validator,
    TimeProvider clock, ILogger<FormEntryService> logger) : IFormEntryService
{
    public Task<Result<FormEntryResponse>> GetEntryAsync(Guid formId, CancellationToken ct) =>
        OperationLog.RunAsync<FormEntryResponse>(logger, clock, "ReadFormEntry", async () =>
        {
            var context = await access.ResolveAsync(formId, ct);
            if (context.IsFailure) return context.Error;
            return await options.DescribeAsync(context.Value.Version, context.Value.Respondent, ct);
        });

    public Task<Result<PagedResult<FormEntryOptionResponse>>> ListOptionsAsync(Guid formId, Guid fieldId,
        FormEntryOptionsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<FormEntryOptionResponse>>(logger, clock, "ListFormEntryOptions", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var context = await access.ResolveAsync(formId, ct);
            if (context.IsFailure) return context.Error;
            return await options.ListAsync(context.Value.Version, fieldId, context.Value.Respondent, request, ct);
        });
}
