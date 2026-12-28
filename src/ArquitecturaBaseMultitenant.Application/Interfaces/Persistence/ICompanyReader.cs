using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lee empresas del tenant activo sin abrir una transacción de escritura.</summary>
public interface ICompanyReader
{
    /// <summary>Solo el nombre y el id de empresas activas del ámbito permitido, en orden estable. Null abarca la organización.</summary>
    Task<IReadOnlyList<MemberDirectoryNameRow>> ListActiveChoicesAsync(IReadOnlySet<Guid>? permitted, int take, CancellationToken ct);

    Task<PagedResult<CompanyRow>> ListAsync(ListCompaniesRequest request, CancellationToken cancellationToken);
    Task<CompanyRow?> FindByIdAsync(Guid companyId, CancellationToken cancellationToken);
    Task<CompanyFilterCountsResponse> CountFiltersAsync(ListCompaniesRequest request,
        CancellationToken cancellationToken);
    Task<bool> ExistsTaxIdAsync(string country, string type, string number, Guid? excludedCompanyId,
        CancellationToken cancellationToken);

    /// <summary>Si la empresa existe en la organización activa y está activa.</summary>
    Task<bool> IsActiveAsync(Guid companyId, CancellationToken cancellationToken);
}
