using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Los cambios de estado de una organización que el Asistente le prepara a un operador (ADR 0068): aprobar, rechazar, suspender,
/// reactivar y cerrar. Solo elige la organización, en el estado que admite el cambio, y lee lo mismo que la lista de
/// «Organizaciones», sin entrar en ella. Ninguna declara el motivo: lo escribe el operador en la ficha. Hecho el cambio, la
/// organización ya no está en ese estado y la propuesta deja de abrirse, también la que preparó otro operador.
/// </summary>
internal sealed class PlatformTenantActionSource(IPlatformReader tenants) : IPlatformAssistantActionSource
{
    private const string TargetPath = "target";

    // El estado desde el que la ficha ofrece cada cambio.
    private static readonly Dictionary<string, TenantStatus> From = new(StringComparer.Ordinal)
    {
        ["tenants.approve"] = TenantStatus.PendingApproval,
        ["tenants.reject"] = TenantStatus.PendingApproval,
        ["tenants.suspend"] = TenantStatus.Active,
        ["tenants.reactivate"] = TenantStatus.Suspended,
        ["tenants.close"] = TenantStatus.Suspended,
    };

    private static readonly IReadOnlyList<AssistantActionDefinition> Actions =
    [
        Define("tenants.approve", "approve", AssistantActionConfirmation.Page, AssistantActionEffect.SendsMessage),
        Define("tenants.reject", "reject", AssistantActionConfirmation.RemoveConfirmation, AssistantActionEffect.SendsMessage),
        Define("tenants.suspend", "suspend", AssistantActionConfirmation.RemoveConfirmation, AssistantActionEffect.None),
        Define("tenants.reactivate", "reactivate", AssistantActionConfirmation.Page, AssistantActionEffect.None),
        Define("tenants.close", "close", AssistantActionConfirmation.RemoveConfirmation, AssistantActionEffect.None),
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    private static AssistantActionDefinition Define(string id, string route, AssistantActionConfirmation confirmation,
        AssistantActionEffect effect) => new()
        {
            Id = id,
            Version = 1,
            Kind = AssistantActionKind.Other,
            Requirement = AssistantActionRequirement.Platform(PlatformPermissions.Tenants.Manage),
            SaveRoute = $"POST api/platform/tenants/{{id}}/{route}",
            Confirmation = confirmation,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = IPlatformAssistantActionSource.WebOnly,
            Screen = "platform.organizations.detail",
            Effect = effect,
            Target = new("GET api/platform/tenants/{id}"),
        };

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Values.Count > 0) return AssistantActionInputs.Invalid(draft.Values[0].Field, ValidationError.ErrorCode);
        var found = await MatchAsync(draft, cancellationToken);
        return found.IsFailure ? AssistantActionInputs.Invalid(TargetPath, found.Error.Code)
            : new AssistantActionResolution(draft.Action, found.Value.Id, found.Value.Version, []);
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var found = await FindAsync(resolution.Action, resolution.TargetId, cancellationToken);
        // Con dos organizaciones del mismo nombre, el subdominio dice cuál es.
        return found.IsFailure ? found.Error
            : new AssistantActionReview(new(found.Value.Id, found.Value.Name, found.Value.Version, found.Value.Slug), []);
    }

    public async Task<Result> ValidateAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var found = await FindAsync(resolution.Action, resolution.TargetId, cancellationToken);
        if (found.IsFailure) return AssistantActionInputs.Invalid(TargetPath, found.Error.Code);
        return found.Value.Version == resolution.BaseVersion ? Result.Success() : RequestErrors.ConcurrencyConflict;
    }

    private async Task<Result<PlatformTenantResponse>> MatchAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (draft.TargetId is not null || draft.CompanyId is not null || !AssistantActionInputs.IsWritten(draft.Target))
            return TenantErrors.NotFound;
        // Las consultas de Plataforma devuelven el id: si el modelo lo trae, es la misma ficha.
        if (Guid.TryParse(draft.Target, out var id)) return await FindAsync(draft.Action, id, ct);
        var ready = await SearchAsync(draft.Target, From[draft.Action.Id], ct);
        if (ready.IsSuccess || ready.Error != TenantErrors.NotFound) return ready;
        // Existe, pero no en el estado que admite el cambio: el modelo lo puede explicar.
        var other = await SearchAsync(draft.Target, null, ct);
        return other.IsSuccess ? TenantErrors.InvalidTransition : other.Error;
    }

    // La búsqueda de la lista también mira al Dueño. Acá cuentan solo el nombre y el subdominio, para no confirmar de quién es.
    private async Task<Result<PlatformTenantResponse>> SearchAsync(string text, TenantStatus? status, CancellationToken ct)
    {
        var page = await tenants.ListTenantsAsync(new ListPlatformTenantsRequest
        {
            Search = AssistantActionInputs.SearchOf(text),
            Status = status,
            PageSize = AssistantActionLimits.Candidates,
        }, ct);
        var exact = page.Items.Where(row => AssistantActionInputs.Same(row.Name, text)
            || (row.Slug is { } slug && AssistantActionInputs.Same(slug, text))).ToArray();
        var candidates = exact.Length > 0 ? exact : page.Items.Where(row => AssistantActionInputs.Contains(row.Name, text)).ToArray();
        // Con más de una página no se sabe si la parecida es la única.
        if (candidates.Length > 1 || (exact.Length == 0 && page.HasNext)) return TenantErrors.Ambiguous;
        return candidates.Length == 1 ? candidates[0] : TenantErrors.NotFound;
    }

    private async Task<Result<PlatformTenantResponse>> FindAsync(AssistantActionDefinition action, Guid? tenantId, CancellationToken ct)
    {
        if (tenantId is not { } id || await tenants.FindTenantAsync(id, ct) is not { } tenant)
            return TenantErrors.NotFound;
        return From.TryGetValue(action.Id, out var status) && tenant.Status == status ? tenant : TenantErrors.InvalidTransition;
    }
}
