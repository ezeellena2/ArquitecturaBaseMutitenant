using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>
/// Los datos de las personas de la organización (E16): definirlos (B3), la tabla de valores y la pestaña «Datos» de la ficha de una
/// persona (B4), y las listas para elegir la fuente, el dato de un filtro y la opción de un dato (B12). Cada ruta solo traduce el
/// pedido y llama a <see cref="IFormPersonDataService"/>. Un dato o una persona ajenos, o con <c>forms</c> apagada, responden 404.
/// </summary>
[ApiController]
[Route("api/organization/forms/person-data")]
[Tags("Forms Person Data")]
[Access(Access.Business)]
[FeatureGate("forms")]
public sealed class BusinessFormPersonDataController(IFormPersonDataService personData) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Forms.PersonDataManage)]
    [ProducesResponseType<PagedResult<FormPersonDataRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> List([FromQuery] FormPersonDataListHttpQuery query, CancellationToken cancellationToken) =>
        (await personData.ListAsync(new ListFormPersonDataRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            Sort = query.Sort,
            Status = query.Status,
        }, cancellationToken)).ToActionResult(this);

    [HttpPost]
    [Idempotent]
    [HasPermission(Permissions.Forms.PersonDataManage)]
    [ProducesResponseType<FormPersonDataRow>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Create([FromBody] CreateFormPersonDataHttpRequest request, CancellationToken cancellationToken) =>
        (await personData.CreateAsync(new CreateFormPersonDataRequest(request.Name, request.Key, request.Type, request.CatalogId),
            cancellationToken)).ToCreatedResult(this, nameof(Update), created => new { id = created.Id });

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Forms.PersonDataManage)]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Update([FromRoute] Guid id, [FromBody] UpdateFormPersonDataHttpRequest request,
        CancellationToken cancellationToken) =>
        (await personData.UpdateAsync(new UpdateFormPersonDataRequest(id, request.Name, request.Type, request.CatalogId, request.IsActive,
            request.Version, request.ConfirmValueRemoval), cancellationToken)).ToActionResult(this);

    /// <summary>Los catálogos a mano activos que pueden ser la fuente de un dato, con sus opciones activas (precisión 2).</summary>
    [HttpGet("catalogs")]
    [HasPermission(Permissions.Forms.PersonDataManage)]
    [ProducesResponseType<PagedResult<FormPersonDataCatalogRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListCatalogs([FromQuery] FormPersonDataLookupHttpQuery query, CancellationToken cancellationToken) =>
        (await personData.ListCatalogsAsync(ToLookups(query), cancellationToken)).ToActionResult(this);

    /// <summary>La tabla de valores: pide los dos permisos, porque muestra a las personas de la organización.</summary>
    [HttpGet("values")]
    [HasPermission(Permissions.Forms.PersonDataManage)]
    [HasPermission(Permissions.Users.Read)]
    [ProducesResponseType<PagedResult<FormPersonDataValuesRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListValues([FromQuery] FormPersonDataValuesHttpQuery query, CancellationToken cancellationToken) =>
        (await personData.ListValuesAsync(new ListFormPersonDataValuesRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            Sort = query.Sort,
            Status = query.Status,
            SortAttributeId = query.SortAttributeId,
        }, cancellationToken)).ToActionResult(this);

    /// <summary>Los datos activos de tipo catálogo, para el «Dato de la persona» de un filtro según quien lo recibe.</summary>
    [HttpGet("options")]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<PagedResult<FormPersonDataOptionRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListOptions([FromQuery] FormPersonDataLookupHttpQuery query, CancellationToken cancellationToken) =>
        (await personData.ListOptionsAsync(ToLookups(query), cancellationToken)).ToActionResult(this);

    /// <summary>Las opciones activas de la fuente de un dato, para cargarlo en la ficha; no concede <c>formcatalogs.read</c>.</summary>
    [HttpGet("{id:guid}/options")]
    [HasPermission(Permissions.Users.Manage)]
    [ProducesResponseType<PagedResult<FormPersonDataChoiceRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListChoices([FromRoute] Guid id, [FromQuery] FormPersonDataLookupHttpQuery query,
        CancellationToken cancellationToken) =>
        (await personData.ListChoicesAsync(id, ToLookups(query), cancellationToken)).ToActionResult(this);

    [HttpGet("members/{memberId:guid}")]
    [HasPermission(Permissions.Users.Manage)]
    [ProducesResponseType<FormMemberPersonDataResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetMember([FromRoute] Guid memberId, CancellationToken cancellationToken) =>
        (await personData.GetMemberAsync(memberId, cancellationToken)).ToActionResult(this);

    [HttpPut("members/{memberId:guid}")]
    [HasPermission(Permissions.Users.Manage)]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> UpdateMember([FromRoute] Guid memberId, [FromBody] UpdateMemberPersonDataHttpRequest request,
        CancellationToken cancellationToken) =>
        (await personData.UpdateMemberAsync(new UpdateMemberPersonDataRequest(memberId, request.Values, request.Version), cancellationToken))
        .ToActionResult(this);

    private static ListFormPersonDataLookupsRequest ToLookups(FormPersonDataLookupHttpQuery query) => new()
    {
        Page = query.Page ?? PagedRequest.DefaultPage,
        PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
        Search = query.Search,
    };
}
