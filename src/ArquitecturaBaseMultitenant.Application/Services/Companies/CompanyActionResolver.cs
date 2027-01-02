using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Companies;

/// <summary>
/// La empresa que nombra una acción del asistente (ADR 0068 §5), para todas las fuentes: se resuelve solo con lo que pide
/// la lista de empresas de la pantalla (<c>companies.read</c> en la organización) y solo entre las activas. Sin ese permiso
/// ninguna se resuelve ni se nombra, como si no existiera: el modelo y la tarjeta no prueban ni muestran nombres que la
/// persona no puede listar.
/// </summary>
internal sealed class CompanyActionResolver(ICompanyReader companies)
{
    /// <summary>Si puede ver las empresas, como lo mira <c>[HasPermission]</c> de <c>GET api/companies</c>.</summary>
    internal static bool CanRead(PermissionsByPlace held) =>
        OrganizationDelegationPolicy.InOrganization(held).Contains(Permissions.Companies.Read);

    /// <summary>La empresa activa por el nombre que escribió el modelo, con su duda; sin el permiso o sin parecida, NotFound.</summary>
    internal async Task<Result<(CompanyRow Company, string? Doubt)>> MatchAsync(PermissionsByPlace held, string? text,
        CancellationToken cancellationToken)
    {
        if (!CanRead(held) || !AssistantActionInputs.IsWritten(text)) return CompanyErrors.NotFound;
        var page = await companies.ListAsync(new ListCompaniesRequest
        {
            Search = AssistantActionInputs.SearchOf(text),
            Status = CompanyStatus.Active,
            PageSize = AssistantActionLimits.Candidates,
        }, cancellationToken);
        var match = AssistantActionInputs.Match(page.Items.Where(company => company.Status == CompanyStatus.Active).ToArray(),
            company => [company.Name], text);
        if (match is not { } found) return CompanyErrors.NotFound;
        return (found.Item, found.Doubt);
    }

    /// <summary>Una página de las empresas activas que puede elegir, con la búsqueda de la pantalla; sin el permiso, ninguna.</summary>
    internal async Task<PagedResult<AssistantActionChoiceRow>> PageAsync(PermissionsByPlace held, string? search, int page,
        CancellationToken cancellationToken)
    {
        var request = new ListCompaniesRequest
        {
            Search = string.IsNullOrWhiteSpace(search) ? null : AssistantActionInputs.SearchOf(search),
            Status = CompanyStatus.Active,
            Page = Math.Max(PagedRequest.DefaultPage, page),
            PageSize = AssistantActionLimits.ChoicesPerPage,
        };
        return CanRead(held)
            ? (await companies.ListAsync(request, cancellationToken)).Map(company => new AssistantActionChoiceRow(company.Id.ToString("D"), company.Name))
            : PagedResult.Empty<AssistantActionChoiceRow>(request);
    }

    /// <summary>Resuelve una empresa por su id exacto o por el nombre de una propuesta.</summary>
    internal async Task<Result<(Guid Id, AssistantActionResolvedValue Resolved, uint Version)>> ResolveValueAsync(PermissionsByPlace held, AssistantActionInput input,
        Guid? companyId, CancellationToken cancellationToken)
    {
        if (input.Value.ValueKind != JsonValueKind.String) return CompanyErrors.NotFound;
        Result<(CompanyRow Company, string? Doubt)> match = companyId is null
            ? await MatchAsync(held, input.Value.GetString(), cancellationToken)
            : await FindActiveAsync(held, companyId, cancellationToken) is { } company ? (company, null) : CompanyErrors.NotFound;
        if (match.IsFailure) return match.Error;

        var id = match.Value.Company.Id;
        return (id, new AssistantActionResolvedValue(input.Field, input.Value, JsonSerializer.SerializeToElement(id), match.Value.Doubt),
            match.Value.Company.Version);
    }

    /// <summary>La empresa activa de una propuesta guardada, por su id; sin el permiso, null, como si ya no estuviera.</summary>
    internal async Task<CompanyRow?> FindActiveAsync(PermissionsByPlace held, Guid? companyId, CancellationToken cancellationToken) =>
        CanRead(held) && companyId is { } id && await companies.FindByIdAsync(id, cancellationToken) is { Status: CompanyStatus.Active } company
            ? company : null;
}
