using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>
/// Las acciones sobre el acceso de una persona que ya está en la organización (ADR 0068): reenviar su invitación, con un botón, y
/// darla de baja o reactivarla, en su ficha. Solo lee, con los mismos permisos y reglas que las rutas.
/// <list type="bullet">
/// <item>El destino de reenviar es la invitación vigente o vencida de la persona que se nombra. Al reenviarla, la ruta emite otra y
/// esta deja de valer: la fuente ya no la resuelve, y así un segundo intento no manda otro mensaje.</item>
/// <item>«Dar de baja» se puede revertir y no es «Quitar de la organización», que es <c>users.remove</c>. Lo que la ruta decide
/// adentro (el último Dueño, una cuenta suspendida) lo sigue diciendo la ruta al guardar.</item>
/// </list>
/// </summary>
internal sealed class OrganizationUserAccessActionSource(
    MemberActionResolver members,
    MemberActionPolicy policy,
    DelegationPermissionsResolver delegation,
    IInvitationReader invitations,
    IEnumerable<IValidator<ChangeOrganizationUserStatusRequest>> statusValidators) : IAssistantActionPreparationSource
{
    internal const string ActiveField = "isActive";
    private const string TargetPath = "target";
    private const string ResendId = "users.invitation.resend";
    private const string StatusId = "users.status.edit";

    private static readonly AssistantActionTarget Member = new("GET api/users/{memberId}");

    public static IReadOnlyList<AssistantActionDefinition> Actions { get; } =
    [
        new()
        {
            Id = ResendId,
            Version = 1,
            Kind = AssistantActionKind.Other,
            Requirement = AssistantActionRequirement.Organization(Permissions.Users.Invite),
            SaveRoute = "POST api/users/invitations/{invitationId}/resend",
            Confirmation = AssistantActionConfirmation.Dialog,
            ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp, "La invitación nueva la firma la persona que la reenvía."),
            Screen = "business.users",
            Effect = AssistantActionEffect.SendsMessage,
            Target = Member,
        },
        new()
        {
            Id = StatusId,
            Version = 1,
            // Hecha, deja de aplicarse a esa persona: así se reconoce guardada, como dar de baja un formulario.
            Kind = AssistantActionKind.Other,
            Requirement = AssistantActionRequirement.Organization(Permissions.Users.Manage),
            SaveRoute = "PUT api/users/{memberId}/status",
            Confirmation = AssistantActionConfirmation.Page,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp, "Dar de baja o reactivar a alguien se confirma en su ficha."),
            Screen = "business.users.detail",
            Effect = AssistantActionEffect.SendsMessage,
            Target = Member,
            Fields = [new() { Name = ActiveField, Type = AssistantActionFieldType.Boolean, Required = true }],
        },
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(Invalid(request.Field, ValidationError.ErrorCode)));
    }

    // Sus campos son fijos: ninguna arma los campos desde su destino.
    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken cancellationToken) => Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.CompanyId is not null) return Invalid(TargetPath, MemberErrors.NotFoundCode);
        var found = draft.TargetId is { } id ? await FindTargetAsync(draft.Action, id, cancellationToken)
            : await members.MatchAsync(draft.Target, cancellationToken);
        if (found.IsFailure) return Invalid(TargetPath, found.Error.Code);
        var target = found.Value;
        if (draft.Action.Id == ResendId)
        {
            if (draft.Values.Count != 0) return Invalid(draft.Values[0].Field, ValidationError.ErrorCode);
            return PendingInvitation(target) is { } invitationId
                ? MemberActionResolver.WithSubject(new(draft.Action, invitationId, target.Version, []), target)
                : Invalid(TargetPath, InvitationErrors.NotFoundCode);
        }

        if (draft.Values is not [{ Field: ActiveField, Value: { ValueKind: JsonValueKind.True or JsonValueKind.False } active }])
            return Invalid(ActiveField, ValidationError.ErrorCode);
        if (await RefusalAsync(target, active.GetBoolean(), cancellationToken) is { } refusal) return Invalid(TargetPath, refusal.Code);
        return MemberActionResolver.WithSubject(new(draft.Action, target.MemberId, target.Version,
            [new(ActiveField, active, active, null)]), target);
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var found = await FindTargetAsync(resolution.Action, resolution.TargetId, cancellationToken);
        if (found.IsFailure) return found.Error;
        var target = found.Value;
        var shown = MemberActionResolver.TargetOf(target, target.Version);
        if (resolution.Action.Id == ResendId)
            return new AssistantActionReview(shown with { Id = resolution.TargetId!.Value }, [])
            {
                Effect = ActionTexts.ResourceManager.GetString(
                    $"Action.{resolution.Action.Key}.Effect{(target.Email is null ? "Phone" : string.Empty)}", CultureInfo.CurrentUICulture),
            };

        if (ActiveOf(resolution) is not { } active) return MemberErrors.InvalidTransition;
        if (await RefusalAsync(target, active, cancellationToken) is { } refusal) return refusal;
        return new AssistantActionReview(shown, [new(ActiveField, JsonSerializer.SerializeToElement(active), StateText(active), null)
        {
            Before = StateText(!active),
        }])
        {
            Effect = active ? ActionTexts.ResourceManager.GetString($"Action.{resolution.Action.Key}.EffectActivate",
                CultureInfo.CurrentUICulture) : null,
        };
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var found = await FindTargetAsync(resolution.Action, resolution.TargetId, cancellationToken);
        if (found.IsFailure) return writing ? found.Error : Invalid(TargetPath, found.Error.Code);
        var target = found.Value;
        if ((expectedVersion ?? resolution.BaseVersion) is { } version && version != target.Version) return RequestErrors.ConcurrencyConflict;
        if (resolution.Action.Id == ResendId)
            return new AssistantActionSaveRequest(new ResendOrganizationInvitationRequest(resolution.TargetId!.Value));

        var request = new ChangeOrganizationUserStatusRequest(target.MemberId, ActiveOf(resolution), expectedVersion ?? target.Version);
        if (await RequestValidator.ValidateAsync(request, statusValidators, cancellationToken) is { } failure)
            return AssistantActionInputs.OnActionFields(failure, property =>
                property == nameof(ChangeOrganizationUserStatusRequest.IsActive) ? ActiveField : TargetPath);
        if (await RefusalAsync(target, request.IsActive!.Value, cancellationToken) is { } refusal)
            return writing ? refusal : Invalid(TargetPath, refusal.Code);
        return new AssistantActionSaveRequest(request);
    }

    // La propuesta de reenviar guarda la invitación, no a la persona: si ya se reenvió, se revocó o se aceptó, deja de existir.
    private async Task<Result<OrganizationUserRow>> FindTargetAsync(AssistantActionDefinition action, Guid? targetId, CancellationToken ct)
    {
        if (action.Id != ResendId) return await members.FindAsync(targetId, ct) is { } member ? member : MemberErrors.NotFound;
        if (targetId is not { } invitationId || await invitations.FindByIdAsync(invitationId, ct) is not { } invitation
            || await members.FindAsync(invitation.MemberId, ct) is not { } invited || PendingInvitation(invited) != invitationId)
            return InvitationErrors.NotFound;
        return invited;
    }

    private static Guid? PendingInvitation(OrganizationUserRow row) => MemberActionPolicy.IsInvited(row) ? row.InvitationId : null;

    // Las reglas de la ruta que se pueden mirar sin bloqueos: el estado de ahora, uno mismo y los permisos de la otra persona.
    private async Task<Error?> RefusalAsync(OrganizationUserRow target, bool active, CancellationToken ct)
    {
        if (target.State != (active ? OrganizationUserState.Inactive : OrganizationUserState.Active)) return MemberErrors.InvalidTransition;
        if (!active && policy.IsSelf(target)) return MemberErrors.CannotDisableSelf;
        return await policy.CanActOnAsync(await delegation.ReadHeldAsync(ct), target, ct) ? null : MemberErrors.HasMorePermissions;
    }

    private static bool? ActiveOf(AssistantActionResolution resolution) => AssistantActionInputs.ResolvedOf(resolution, ActiveField) is
    { ValueKind: JsonValueKind.True or JsonValueKind.False } active ? active.GetBoolean() : null;

    private static string? StateText(bool active) => ActionTexts.ResourceManager.GetString(
        $"Action.{StatusId}@1.Value.{(active ? "Active" : "Inactive")}", CultureInfo.CurrentUICulture);

    private static ValidationError Invalid(string path, string code) => AssistantActionInputs.Invalid(path, code);
}
