using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>
/// Los datos de las personas de la organización (E16): definirlos (B3), la tabla de valores y la pestaña «Datos» de la ficha de una
/// persona (B4), y las listas para elegir la fuente, el dato de un filtro y la opción de un dato. Contrato publicado en la K1: cada
/// ruta responde 501 hasta que su tarea la conecte con su servicio. Un dato o una persona ajenos, o con <c>forms</c> apagada,
/// responden 404.
/// </summary>
[ApiController]
[Route("api/organization/forms/person-data")]
[Tags("Forms Person Data")]
[Access(Access.Business)]
[FeatureGate("forms")]
public sealed class BusinessFormPersonDataController : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Forms.PersonDataManage)]
    [ProducesResponseType<PagedResult<FormPersonDataRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult List([FromQuery] FormPersonDataListHttpQuery query) => Pending();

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
    [ProducesProblem(501)]
    public IActionResult Create([FromBody] CreateFormPersonDataHttpRequest request) => Pending();

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Forms.PersonDataManage)]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult Update([FromRoute] Guid id, [FromBody] UpdateFormPersonDataHttpRequest request) => Pending();

    /// <summary>Los catálogos a mano activos que pueden ser la fuente de un dato, con sus opciones activas (precisión 2).</summary>
    [HttpGet("catalogs")]
    [HasPermission(Permissions.Forms.PersonDataManage)]
    [ProducesResponseType<PagedResult<FormPersonDataCatalogRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListCatalogs([FromQuery] FormPersonDataLookupHttpQuery query) => Pending();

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
    [ProducesProblem(501)]
    public IActionResult ListValues([FromQuery] FormPersonDataValuesHttpQuery query) => Pending();

    /// <summary>Los datos activos de tipo catálogo, para el «Dato de la persona» de un filtro según quien lo recibe.</summary>
    [HttpGet("options")]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<PagedResult<FormPersonDataOptionRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListOptions([FromQuery] FormPersonDataLookupHttpQuery query) => Pending();

    /// <summary>Las opciones activas de la fuente de un dato, para cargarlo en la ficha; no concede <c>formcatalogs.read</c>.</summary>
    [HttpGet("{id:guid}/options")]
    [HasPermission(Permissions.Users.Manage)]
    [ProducesResponseType<PagedResult<FormPersonDataChoiceRow>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListChoices([FromRoute] Guid id, [FromQuery] FormPersonDataLookupHttpQuery query) => Pending();

    [HttpGet("members/{memberId:guid}")]
    [HasPermission(Permissions.Users.Manage)]
    [ProducesResponseType<FormMemberPersonDataResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetMember([FromRoute] Guid memberId) => Pending();

    [HttpPut("members/{memberId:guid}")]
    [HasPermission(Permissions.Users.Manage)]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult UpdateMember([FromRoute] Guid memberId, [FromBody] UpdateMemberPersonDataHttpRequest request) => Pending();

    private IActionResult Pending() => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}
