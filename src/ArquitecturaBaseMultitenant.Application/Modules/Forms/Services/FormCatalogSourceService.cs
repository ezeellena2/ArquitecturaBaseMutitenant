using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Las fuentes de los catálogos con filtros (E12, C2, C12, §4 y §4b), sin SQL configurable (ADR 0053): la definición cerrada de
/// «Miembros», las listas de roles, empresas, etiquetas y ejemplos, y la vista previa, que valida los filtros contra la fuente y
/// no escribe nada. Los miembros los lee el núcleo y los contactos llegan por un puerto neutral: Forms nunca referencia a
/// WhatsApp, y sin el canal no hay contactos. Ninguna lista lleva correos ni teléfonos. Quien no tiene los permisos de la fuente
/// (KAN-158 y KAN-159) recibe los datos acotados o una respuesta vacía con su motivo en lugar de 403: el de los contactos lo decide
/// el canal por el mismo puerto, y el de los miembros, el núcleo.
/// </summary>
internal sealed class FormCatalogSourceService(IMemberDirectoryReader members, IStructuredContactSource contacts,
    FormCatalogFiltersPolicy filters, FormCatalogPreviewBuilder preview,
    IRequestValidator validator, TimeProvider clock, ILogger<FormCatalogSourceService> logger) : IFormCatalogSourceService
{
    public Task<Result<FormCatalogSourceResponse>> GetMembersSourceAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "GetFormCatalogMembersSource", () => Task.FromResult(Result.Success(MembersCatalogSource.Definition)));

    public Task<Result<PagedResult<FormCatalogReference>>> ListRolesAsync(ListFormCatalogLookupsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, clock, "ListFormCatalogRoles", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var page = await members.ListRolesAsync(request, cancellationToken);
            return Result.Success(page.Map(row => new FormCatalogReference(row.Id, row.Name)));
        });
    }

    public Task<Result<PagedResult<FormCatalogReference>>> ListCompaniesAsync(ListFormCatalogLookupsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, clock, "ListFormCatalogCompanies", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var page = await members.ListCompaniesAsync(request, cancellationToken);
            return Result.Success(page.Map(row => new FormCatalogReference(row.Id, row.Name)));
        });
    }

    public Task<Result<PagedResult<FormCatalogTagRow>>> ListContactTagsAsync(ListFormCatalogLookupsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, clock, "ListFormCatalogContactTags", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var page = await contacts.ListTagsAsync(request, cancellationToken);
            return Result.Success(page.Map(tag => new FormCatalogTagRow(tag.Name, tag.Contacts)));
        });
    }

    public Task<Result<PagedResult<FormCatalogSampleMemberRow>>> ListSampleMembersAsync(ListFormCatalogLookupsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync(logger, clock, "ListFormCatalogSampleMembers", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var canReadUsers = await filters.CanReadMemberDetailsAsync(cancellationToken);
            var page = await members.ListSamplesAsync(request, cancellationToken);
            return Result.Success(page.Map(row => new FormCatalogSampleMemberRow(row.MemberId, row.Name,
                canReadUsers ? [.. row.Companies.Take(FormCatalogLimits.MaxSampleMemberNames)] : [],
                canReadUsers ? [.. row.Roles.Take(FormCatalogLimits.MaxSampleMemberNames)] : [])));
        });
    }

    public Task<Result<FormCatalogSampleContactsResponse>> ListSampleContactsAsync(ListFormCatalogLookupsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormCatalogSampleContactsResponse>(logger, clock, "ListFormCatalogSampleContacts", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await contacts.IsRestrictedForCurrentUserAsync(cancellationToken))
                return FormCatalogSampleContactsResponse.Restricted(request.Page, request.PageSize,
                    FormCatalogSourceRestrictions.CustomersPermissionRequired);
            var page = await contacts.ListPageAsync(request, cancellationToken);
            return FormCatalogSampleContactsResponse.FromPage(page.Map(contact => new FormCatalogSampleContactRow(contact.Id, contact.Name)));
        });
    }

    public Task<Result<FormCatalogPreviewResponse>> PreviewAsync(FormCatalogPreviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormCatalogPreviewResponse>(logger, clock, "PreviewFormCatalog", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var source = request.Source!.Value;
            if (source == FormCatalogSource.Contacts && await contacts.IsRestrictedForCurrentUserAsync(cancellationToken))
                return new FormCatalogPreviewResponse([], 0, false, FormCatalogSourceRestrictions.CustomersPermissionRequired);
            if (source == FormCatalogSource.Members && !await filters.CanPreviewMembersAsync(cancellationToken))
            {
                return new FormCatalogPreviewResponse([], 0, false, FormCatalogSourceRestrictions.MembersPreviewPermissionRequired);
            }
            var decided = await filters.DecideAsync(source, request.Filters!,
                FormCatalogFiltersPolicy.SampleOf(source, request.SampleMemberId, request.SampleContactId), cancellationToken);
            if (decided.IsFailure) return decided.Error;
            return await preview.BuildAsync(source, decided.Value, cancellationToken);
        });
    }

    public Task<Result<FormCatalogOfferPreviewResponse>> PreviewOfferAsync(FormCatalogOfferPreviewRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormCatalogOfferPreviewResponse>(logger, clock, "PreviewFormCatalogOffer", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var withSampleData = request.SampleMemberId is not null && await filters.CanReadPersonDataAsync(cancellationToken);
            return await preview.BuildOfferAsync(request, withSampleData, cancellationToken);
        });
    }

    public Task<Result<FormCatalogOfferMaximumsResponse>> GetOfferMaximumsAsync(FormCatalogOfferMaximumsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<FormCatalogOfferMaximumsResponse>(logger, clock, "GetFormCatalogOfferMaximums", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            return await preview.BuildMaximumsAsync(request, cancellationToken);
        });
    }
}
