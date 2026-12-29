using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Lee y guarda los colores y la letra de la organización activa desde cualquier canal autorizado.</summary>
internal sealed class OrganizationBrandService(IOrganizationBrandReader reader, OrganizationBrandWriter writer,
    ITenantContext tenant, IRequestValidator validator, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<OrganizationBrandService> logger) : IOrganizationBrandService
{
    public Task<Result<OrganizationBrandResponse>> GetAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<OrganizationBrandResponse>(logger, clock, "GetOrganizationBrand", async () =>
            OrganizationBrandBuilder.Detail(tenant.RequiredTenantId, await reader.FindDetailAsync(cancellationToken)));

    public Task<Result<UpdateOrganizationBrandResponse>> UpdateAsync(UpdateOrganizationBrandRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<UpdateOrganizationBrandResponse>(logger, clock, "UpdateOrganizationBrand", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return FieldError(invalid);
            var colors = OrganizationBrandBuilder.Choices(request.Colors!);
            var font = BrandFont.Create(request.Font).Value;
            try
            {
                var saved = await unitOfWork.ExecuteInTransactionAsync(
                    ct => writer.SaveAsync(request.Version!.Value, colors, font, ct), CommitPolicy.OnSuccess, cancellationToken);
                if (saved.IsFailure) return saved.Error;
                return new UpdateOrganizationBrandResponse(saved.Value.Version, OrganizationBrandBuilder.Adjustments(colors));
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName is
                UniqueKeys.OrganizationBrand or UniqueKeys.OrganizationBrandRevision)
            {
                throw new ConcurrencyConflictException("The organization brand changed concurrently.", exception);
            }
        });
    }

    private static ValidationError FieldError(ValidationError invalid)
    {
        var error = invalid.Errors.Keys.Any(key => key.StartsWith("colors.", StringComparison.Ordinal))
            ? BrandErrors.ColorInvalid : invalid.Errors.ContainsKey("font") ? BrandErrors.FontUnknown : null;
        return error is null ? invalid : new ValidationError(error.Code, error.Description, invalid.Errors);
    }
}
