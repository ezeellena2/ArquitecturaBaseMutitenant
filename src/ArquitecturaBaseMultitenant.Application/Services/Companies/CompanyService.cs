using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Companies;

/// <summary>Administra empresas del tenant activo y asigna al creador como su primer administrador.</summary>
internal sealed class CompanyService(
    ICompanyReader reader,
    ICompanyRepository companies,
    CompanyCreator creator,
    CompanyReferenceDataResolver referenceData,
    IRequestValidator validator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<CompanyService> logger) : ICompanyService
{
    public Task<Result<PagedResult<CompanyResponse>>> ListAsync(ListCompaniesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, timeProvider, "ListCompanies", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var page = await reader.ListAsync(request, cancellationToken);
            return Result.Success(page.Map(ToResponse));
        });
    }

    public Task<Result<CompanyFilterCountsResponse>> GetFilterCountsAsync(ListCompaniesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, timeProvider, "GetCompanyFilterCounts", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return Result.Success(await reader.CountFiltersAsync(request, cancellationToken));
        });
    }

    public Task<Result<CompanyResponse>> GetAsync(Guid companyId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<CompanyResponse>(logger, timeProvider, "GetCompany", async () =>
        {
            var company = await reader.FindByIdAsync(companyId, cancellationToken);
            return company is null ? CompanyErrors.NotFound : ToResponse(company);
        });

    public Task<Result<Guid>> CreateAsync(CreateCompanyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, timeProvider, "CreateCompany", async () =>
        {
            request = request with { Name = TextNormalizer.CleanName(request.Name) };
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var taxId = await referenceData.ResolveTaxIdAsync(current: null, request.TaxIdNumber, cancellationToken);
            if (taxId.IsFailure) return taxId.Error;
            var timeZone = await referenceData.ResolveTimeZoneAsync(request.TimeZoneId, cancellationToken);
            if (timeZone.IsFailure) return timeZone.Error;

            var created = Company.Create(request.Name, taxId.Value, timeZone.Value);
            if (created.IsFailure) return created.Error;
            try
            {
                return await unitOfWork.ExecuteInTransactionAsync(ct => creator.CreateAsync(created.Value, ct),
                    CommitPolicy.OnSuccess, cancellationToken);
            }
            catch (UniqueConstraintViolationException exception)
                when (exception.ConstraintName == UniqueKeys.CompanyTaxId)
            {
                return CompanyErrors.TaxIdAlreadyUsed;
            }
        });
    }

    public Task<Result<VersionResponse>> UpdateAsync(UpdateCompanyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<VersionResponse>(logger, timeProvider, "UpdateCompany", async () =>
        {
            request = request with { Name = TextNormalizer.CleanName(request.Name) };
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var timeZone = await referenceData.ResolveTimeZoneAsync(request.TimeZoneId, cancellationToken);
            if (timeZone.IsFailure) return timeZone.Error;

            try
            {
                return VersionResponse.Of(await unitOfWork.ExecuteInTransactionAsync<Result<Company>>(async ct =>
                {
                    var company = await companies.GetByIdAsync(request.CompanyId, request.Version!.Value, ct);
                    if (company is null) return CompanyErrors.NotFound;
                    var taxId = await referenceData.ResolveTaxIdAsync(company.TaxId, request.TaxIdNumber, ct);
                    if (taxId.IsFailure) return taxId.Error;
                    if (taxId.Value is { } requestedTaxId
                        && await reader.ExistsTaxIdAsync(requestedTaxId.Country, requestedTaxId.Type,
                            requestedTaxId.Number, company.Id, ct))
                        return CompanyErrors.TaxIdAlreadyUsed;
                    var updated = company.Update(request.Name, taxId.Value, timeZone.Value);
                    if (updated.IsFailure) return updated.Error;
                    companies.MarkUpdated(company);
                    return company;
                }, CommitPolicy.OnSuccess, cancellationToken));
            }
            catch (UniqueConstraintViolationException exception)
                when (exception.ConstraintName == UniqueKeys.CompanyTaxId)
            {
                return CompanyErrors.TaxIdAlreadyUsed;
            }
        });
    }

    public Task<Result<VersionResponse>> ChangeStatusAsync(ChangeCompanyStatusRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<VersionResponse>(logger, timeProvider, "ChangeCompanyStatus", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return VersionResponse.Of(await unitOfWork.ExecuteInTransactionAsync<Result<Company>>(async ct =>
            {
                var company = await companies.GetByIdAsync(request.CompanyId, request.Version!.Value, ct);
                if (company is null) return CompanyErrors.NotFound;
                company.SetStatus(request.Status!.Value);
                companies.MarkUpdated(company);
                return company;
            }, CommitPolicy.OnSuccess, cancellationToken));
        });
    }

    private static CompanyResponse ToResponse(CompanyRow company) => new(company.Id, company.Name,
        company.TaxCountry is null || company.TaxType is null || company.TaxNumber is null ? null
            : new CompanyTaxIdResponse(company.TaxCountry, company.TaxType, company.TaxNumber),
        company.TimeZoneId, company.Status, company.MemberCount, company.Version, company.CreatedAtUtc);
}
