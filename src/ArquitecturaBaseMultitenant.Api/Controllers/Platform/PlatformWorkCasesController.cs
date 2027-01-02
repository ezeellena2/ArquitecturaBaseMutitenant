using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Contracts.Platform;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Hosting;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Platform;

/// <summary>
/// Los casos trabados de una organización por vez, después de dejar el motivo, y las intervenciones sobre uno. La referencia de la consulta va en
/// <c>X-Case-Scope</c> y nunca en la dirección.
/// </summary>
[ApiController]
[Route("api/platform/stuck-work")]
[Tags("Trabajos de Plataforma")]
[Access(Access.Platform)]
[NoStore]
public sealed class PlatformWorkCasesController(IPlatformWorkCaseService cases, IPlatformWorkInterventionService interventions) : ControllerBase
{
    private const string ScopeHeader = "X-Case-Scope";

    [HttpPost("scopes")]
    [HasPlatformPermission(PlatformPermissions.Jobs.Inspect)]
    [IdempotencyDurable]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ProducesResponseType<WorkScopeResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Open([FromBody] OpenWorkScopeHttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (await cases.OpenAsync(request.ToModel(), ct)).ToActionResult(this);
    }

    [HttpGet("cases")]
    [HasPlatformPermission(PlatformPermissions.Jobs.Inspect)]
    [ProducesResponseType<CursorResult<WorkCaseResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> List([FromHeader(Name = ScopeHeader)] string? scope, [FromQuery] string? functionKey,
        [FromQuery] WorkState? state, [FromQuery] string? cursor, CancellationToken ct) =>
        (await cases.ListAsync(scope, new ListWorkCasesRequest(functionKey, state, cursor), ct)).ToActionResult(this);

    [HttpGet("cases/{caseRef}")]
    [HasPlatformPermission(PlatformPermissions.Jobs.Inspect)]
    [ProducesResponseType<WorkCaseDetailResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Find([FromHeader(Name = ScopeHeader)] string? scope, [FromRoute] string caseRef,
        [FromQuery] string? cursor, CancellationToken ct) =>
        (await cases.FindAsync(scope, caseRef, cursor, ct)).ToActionResult(this);

    [HttpPost("cases/{caseRef}/take")]
    [HasPlatformPermission(PlatformPermissions.Jobs.Review)]
    [Idempotent]
    [ProducesResponseType<WorkCaseFollowUpResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Take([FromHeader(Name = ScopeHeader)] string? scope, [FromRoute] string caseRef,
        [FromBody] FollowWorkCaseHttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (await interventions.TakeAsync(scope, caseRef, request.ToModel(), ct)).ToActionResult(this);
    }

    [HttpPost("cases/{caseRef}/release")]
    [HasPlatformPermission(PlatformPermissions.Jobs.Review)]
    [Idempotent]
    [ProducesResponseType<WorkCaseFollowUpResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Release([FromHeader(Name = ScopeHeader)] string? scope, [FromRoute] string caseRef,
        [FromBody] FollowWorkCaseHttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (await interventions.ReleaseAsync(scope, caseRef, request.ToModel(), ct)).ToActionResult(this);
    }

    /// <summary>Anota qué se comprobó de un resultado dudoso. No reenvía nada.</summary>
    [HttpPost("cases/{caseRef}/reconcile")]
    [HasPlatformPermission(PlatformPermissions.Jobs.Review)]
    [Idempotent]
    [ProducesResponseType<WorkCaseFollowUpResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Reconcile([FromHeader(Name = ScopeHeader)] string? scope, [FromRoute] string caseRef,
        [FromBody] ReconcileWorkCaseHttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (await interventions.ReconcileAsync(scope, caseRef, request.ToModel(), ct)).ToActionResult(this);
    }

    /// <summary>Muestra qué archivos se volverían a pedir, sin pedirlos.</summary>
    [HttpGet("cases/{caseRef}/recovery")]
    [HasPlatformPermission(PlatformPermissions.Jobs.Recover)]
    [ProducesResponseType<WorkCaseRecoveryPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> PreviewRecovery([FromHeader(Name = ScopeHeader)] string? scope, [FromRoute] string caseRef,
        CancellationToken ct) =>
        (await interventions.PreviewRecoveryAsync(scope, caseRef, ct)).ToActionResult(this);

    [HttpPost("cases/{caseRef}/recovery")]
    [HasPlatformPermission(PlatformPermissions.Jobs.Recover)]
    [Idempotent]
    [ProducesResponseType<WorkCaseRecoveryResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Recover([FromHeader(Name = ScopeHeader)] string? scope, [FromRoute] string caseRef,
        [FromBody] RecoverWorkCaseHttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (await interventions.RecoverAsync(scope, caseRef, request.ToModel(), ct)).ToActionResult(this);
    }
}
