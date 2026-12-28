using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;

/// <summary>
/// Solo dice si una empresa está activa, lo único que el <c>PermissionService</c> pregunta: para quien no es miembro de
/// esa empresa valen los roles de organización si está activa. Cuenta las preguntas; lo demás no se usa.
/// </summary>
internal sealed class CompanyActivityReader(params Guid[] active) : ICompanyReader
{
    public int Checks { get; private set; }

    public Task<IReadOnlyList<MemberDirectoryNameRow>> ListActiveChoicesAsync(IReadOnlySet<Guid>? permitted, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MemberDirectoryNameRow>>([.. active.Where(id => permitted is null || permitted.Contains(id))
            .Take(take).Select((id, index) => new MemberDirectoryNameRow(id, index == 0 ? "Delta Norte" : "Delta Sur"))]);

    public Task<bool> IsActiveAsync(Guid companyId, CancellationToken cancellationToken)
    {
        Checks++;
        return Task.FromResult(active.Contains(companyId));
    }

    public Task<PagedResult<CompanyRow>> ListAsync(ListCompaniesRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public Task<CompanyRow?> FindByIdAsync(Guid companyId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
    public Task<CompanyFilterCountsResponse> CountFiltersAsync(ListCompaniesRequest request,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<bool> ExistsTaxIdAsync(string country, string type, string number, Guid? excludedCompanyId,
        CancellationToken cancellationToken) => throw new NotSupportedException();
}
