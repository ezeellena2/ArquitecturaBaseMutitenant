using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Companies;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>
/// Las acciones de Usuarios (ADR 0068): invitar, cambiar roles y quitar de la organización, con el requisito de su ruta.
/// Solo lee, con los readers del área, lo que tiene quien pide (<see cref="DelegationPermissionsResolver"/>) y la misma
/// <see cref="OrganizationDelegationPolicy"/> que usa el <c>Guard</c> de la ruta (0061): un rol se resuelve solo si quien pide
/// lo puede dar donde se da (en la organización, o en esa empresa), y una persona, solo si quien pide tiene todo lo que ella
/// tiene. Qué roles da, quita o vuelve a dar un cambio lo decide <see cref="OrganizationUserRoleChangePolicy"/>, la misma
/// regla que la ruta. Valida armando el mismo pedido que la pantalla. Lo que la ruta decide adentro (el último Dueño, una
/// cuenta que ya es miembro) lo sigue diciendo la ruta al guardar.
/// <list type="bullet">
/// <item>Un <c>Choices</c> se escribe como una lista: cada elemento es un nombre (sumar) o <c>{op: "add" | "remove", value}</c>;
/// al crear solo se suma. Se resuelve como <c>[{op, id, doubt?}]</c>.</item>
/// <item>Un nombre igual o un parecido único resuelven. Varios parecidos sin un único exacto dejan una duda. Sin
/// coincidencia, vuelve al modelo con la ruta del elemento. Sumar busca con el lector (<see cref="RoleActionResolver"/>);
/// quitar elige entre los que la persona tiene ahí.</item>
/// <item>La empresa y los roles se resuelven y se nombran solo con lo que piden sus listas en el diálogo de siempre
/// (<c>companies.read</c> y <c>roles.read</c>), que <c>users.invite</c> y <c>users.manage</c> no traen: sin eso, como si no
/// existieran.</item>
/// <item>El destino es una persona de la organización por su nombre o su correo (<see cref="MemberActionResolver"/>); con varias
/// parecidas vuelve al modelo con <see cref="MemberErrors.AmbiguousCode"/>.</item>
/// </list>
/// Elegir por nombre, leer un elemento y aplicar las operaciones es de <see cref="AssistantActionInputs"/>, igual para todas las
/// fuentes.
/// </summary>
internal sealed class OrganizationUserActionSource(
    MemberActionResolver members,
    CompanyActionResolver companies,
    RoleActionResolver roles,
    DelegationPermissionsResolver delegation,
    IEnumerable<IValidator<InviteOrganizationUserRequest>> inviteValidators,
    IEnumerable<IValidator<UpdateOrganizationUserRequest>> updateValidators,
    MemberActionPolicy policy) : IAssistantActionPreparationSource
{
    internal const string EmailField = "email";
    internal const string RolesField = "roles";
    internal const string CompanyField = "company";
    internal const string CompanyRolesField = "companyRoles";
    private const string TargetPath = "target";

    private static readonly AssistantActionField[] RoleFields =
    [
        new() { Name = RolesField, Type = AssistantActionFieldType.Choices },
        new() { Name = CompanyField, Type = AssistantActionFieldType.Record },
        new() { Name = CompanyRolesField, Type = AssistantActionFieldType.Choices, DependsOn = CompanyField },
    ];

    private static readonly AssistantActionTarget Member = new("GET api/users/{memberId}");

    public static IReadOnlyList<AssistantActionDefinition> Actions { get; } =
    [
        new()
        {
            Id = "users.invite",
            HasView = true,
            Version = 1,
            Kind = AssistantActionKind.Create,
            Requirement = AssistantActionRequirement.Organization(Permissions.Users.Invite),
            SaveRoute = "POST api/users/invitations",
            Confirmation = AssistantActionConfirmation.Dialog,
            ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization,
            Screen = "business.users",
            Effect = AssistantActionEffect.SendsMessage,
            Fields = [new() { Name = EmailField, Type = AssistantActionFieldType.Email, Required = true, MaxLength = Email.MaxLength }, .. RoleFields],
        },
        new()
        {
            Id = "users.edit",
            HasView = true,
            Version = 1,
            Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.Users.Manage),
            SaveRoute = "PUT api/users/{memberId}",
            Confirmation = AssistantActionConfirmation.Page,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization,
            Screen = "business.users.detail",
            Target = Member,
            Fields = RoleFields,
        },
        new()
        {
            Id = "users.remove",
            HasView = true,
            Version = 1,
            Kind = AssistantActionKind.Remove,
            Requirement = AssistantActionRequirement.Organization(Permissions.Users.Manage),
            SaveRoute = "DELETE api/users/{memberId}",
            Confirmation = AssistantActionConfirmation.RemoveConfirmation,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization,
            Screen = "business.users.detail",
            // Quitar le avisa a la persona que deja la organización (OrganizationMembershipEndNotifier).
            Effect = AssistantActionEffect.SendsMessage,
            Target = Member,
        },
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    /// <summary>
    /// Las empresas que puede ver, o los roles que puede dar: los de la organización, o los que valen en la empresa del campo del
    /// que depende. Filtra antes de paginar: una página no llega vacía si hay más. Sin <c>roles.read</c>, ningún rol.
    /// </summary>
    public async Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Field is not (RolesField or CompanyRolesField or CompanyField)) return Invalid(request.Field, ValidationError.ErrorCode);
        var held = await delegation.ReadHeldAsync(cancellationToken);
        if (request.Field == CompanyField) return await companies.PageAsync(held, request.Search, request.Page, cancellationToken);
        var page = Math.Max(PagedRequest.DefaultPage, request.Page);
        if (!RoleActionResolver.CanRead(held)) return new PagedResult<AssistantActionChoiceRow>([], page, AssistantActionLimits.ChoicesPerPage, 0);
        Guid? companyId = null;
        if (request.Field == CompanyRolesField && request.DependsOnId is { } chosen)
        {
            if (await companies.FindActiveAsync(held, chosen, cancellationToken) is not { } company) return CompanyErrors.NotFound;
            companyId = company.Id;
        }
        else if (request.Field == CompanyRolesField && !string.IsNullOrWhiteSpace(request.DependsOnValue))
        {
            var company = await companies.MatchAsync(held, request.DependsOnValue, cancellationToken);
            if (company.IsFailure) return company.Error;
            companyId = company.Value.Company.Id;
        }
        return await roles.PageAllowedAsync(Place(request.Field == RolesField, companyId) with
        {
            Search = string.IsNullOrWhiteSpace(request.Search) ? null : AssistantActionInputs.SearchOf(request.Search),
        }, page, role => request.Field == RolesField || companyId is not null ? FitsPlace(role, companyId) && CanGrant(held, role, companyId)
            : OrganizationDelegationPolicy.CanGrantListedRole(held, role.Scope, role.CompanyId, role.Permissions, companyId: null),
            cancellationToken);
    }

    private async Task<Result<OrganizationUserRow>> ResolveTargetAsync(AssistantActionDraft draft, PermissionsByPlace held,
        CancellationToken cancellationToken)
    {
        OrganizationUserRow target;
        if (draft.TargetId is { } targetId)
        {
            if (await members.FindAsync(targetId, cancellationToken) is not { } member) return MemberErrors.NotFound;
            target = member;
        }
        else
        {
            var found = await members.MatchAsync(draft.Target, cancellationToken);
            if (found.IsFailure) return Invalid(TargetPath, found.Error.Code);
            target = found.Value;
        }
        if (!await CanActOnAsync(held, draft.Action, target, cancellationToken))
            return draft.RequireExactReferences ? MemberErrors.HasMorePermissions : Invalid(TargetPath, MemberErrors.HasMorePermissionsCode);
        return target;
    }

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var action = draft.Action;
        var held = await delegation.ReadHeldAsync(cancellationToken);
        OrganizationUserRow? target = null;
        if (action.Target is not null)
        {
            var found = await ResolveTargetAsync(draft, held, cancellationToken);
            if (found.IsFailure) return found.Error;
            target = found.Value;
        }

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var values = new List<AssistantActionResolvedValue>();
        var inputs = draft.Values.ToDictionary(value => value.Field, StringComparer.Ordinal);
        if (inputs.TryGetValue(EmailField, out var email))
        {
            var created = Email.Create(email.Value.ValueKind == JsonValueKind.String ? email.Value.GetString() : null);
            if (created.IsFailure) errors[EmailField] = [EmailErrors.InvalidCode];
            else values.Add(new(EmailField, email.Value, JsonSerializer.SerializeToElement(created.Value.Value), null));
        }

        var context = new RoleInputContext(held, action.Kind, values, errors, draft.RequireExactReferences, draft.ForReview);
        Guid? companyId = null;
        if (inputs.TryGetValue(CompanyField, out var companyInput))
        {
            var company = await companies.ResolveValueAsync(held, companyInput, draft.CompanyId, cancellationToken);
            if (company.IsFailure)
            {
                if (draft.RequireExactReferences) return company.Error;
                errors[CompanyField] = [company.Error.Code];
            }
            else
            {
                companyId = company.Value.Id;
                context.Confirmation.Company(company.Value.Id, company.Value.Version);
                values.Add(company.Value.Resolved);
            }
        }

        if (inputs.TryGetValue(RolesField, out var organizationRoles))
            await ResolveRolesAsync(organizationRoles, null, target?.Roles, context, cancellationToken);
        if (inputs.TryGetValue(CompanyRolesField, out var companyRoles))
        {
            if (!inputs.ContainsKey(CompanyField)) errors[CompanyField] = [CompanyErrors.NotFoundCode];
            else if (companyId is { } id)
                await ResolveRolesAsync(companyRoles, id, target?.Companies.Where(row => row.CompanyId == id).SelectMany(row => row.Roles),
                    context, cancellationToken);
        }

        if (draft.RequireExactReferences && errors.Values.Any(codes => codes.Contains(MemberErrors.RolesNotHeldCode, StringComparer.Ordinal)))
            return MemberErrors.RolesNotHeld;
        return AssistantActionInputs.Close(draft, MemberActionResolver.WithSubject(
            new AssistantActionResolution(action, target?.MemberId, target?.Version, values)
            {
                CompanyId = companyId,
                NeedsScreen = context.Confirmation.NeedsScreen,
                References = context.Confirmation.References,
            }, target), errors);
    }

    // Sus campos son fijos: ninguna de sus acciones arma los campos desde su destino.
    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));

    /// <summary>
    /// Vuelve a leer por id la persona, la empresa y cada rol, con lo que quien pide tiene ahora: lo que ya no está, o lo que
    /// ya no puede ver, es <c>NotFound</c>, y lo que ya no puede dar, o una persona sobre la que ya no puede actuar,
    /// <c>Forbidden</c>.
    /// </summary>
    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var action = resolution.Action;
        var held = await delegation.ReadHeldAsync(cancellationToken);
        OrganizationUserRow? member = null;
        AssistantActionTargetView? target = null;
        if (action.Target is not null)
        {
            if (await members.FindAsync(resolution.TargetId, cancellationToken) is not { } row) return MemberErrors.NotFound;
            if (!await CanActOnAsync(held, action, row, cancellationToken)) return MemberErrors.HasMorePermissions;
            member = row;
            target = MemberActionResolver.TargetOf(row, row.Version);
        }

        var views = new List<AssistantActionValueView>();
        var confirmation = new InvitationPolicy();
        Guid? companyId = null;
        foreach (var value in resolution.Values)
        {
            switch (value.Field)
            {
                case EmailField:
                    views.Add(new(EmailField, value.Resolved ?? value.Written, null, value.Doubt));
                    break;
                case CompanyField:
                    if (await companies.FindActiveAsync(held, AssistantActionInputs.IdOf(value.Resolved), cancellationToken) is not { } company)
                        return CompanyErrors.NotFound;
                    companyId = company.Id;
                    confirmation.Company(company.Id, company.Version);
                    views.Add(new(CompanyField, JsonSerializer.SerializeToElement(company.Id.ToString("D")), company.Name, value.Doubt));
                    break;
            }
        }
        var roleValues = resolution.Values.Where(value => value.Field is RolesField or CompanyRolesField)
            .Select(value => (value.Field, Ops: AssistantActionInputs.OpsOf<Guid>(value.Resolved))).ToArray();
        if (roleValues.Any(value => value.Field == CompanyRolesField) && companyId is null) return CompanyErrors.NotFound;
        if (roleValues.Any(value => value.Ops.Length > 0) && !RoleActionResolver.CanRead(held)) return RoleErrors.NotFound;
        var known = await roles.ListByIdsAsync(roleValues.SelectMany(value => value.Ops).Select(op => op.Id), cancellationToken);
        var current = MemberActionPolicy.Assignments(member).ToHashSet();
        var granted = new List<(RoleRow Role, Guid? Place)>();
        foreach (var value in roleValues)
        {
            var place = value.Field == RolesField ? null : companyId;
            foreach (var element in value.Ops)
            {
                if (!known.TryGetValue(element.Id, out var role) || !FitsPlace(role, place)) return RoleErrors.NotFound;
                if (!CanGrant(held, role, place)) return MemberErrors.RolesNotHeld;
                confirmation.Role(role);
                if (element.Op == AssistantActionInputs.Add) granted.Add((role, place));
                var label = RoleTexts.Name(role.Name);
                views.Add(new(value.Field, JsonSerializer.SerializeToElement(new { op = element.Op, id = role.Id.ToString("D") }),
                    label, element.Doubt)
                { Before = current.Contains((role.Id, place)) ? label : null });
            }
        }
        return Explain(action, member, companyId, granted,
            new AssistantActionReview(target, views) { NeedsScreen = confirmation.NeedsScreen, References = confirmation.References });
    }

    // Lo que ayuda a decidir: qué se da al invitar, qué se pierde al quitar y cómo está hoy al cambiar roles.
    private static AssistantActionReview Explain(AssistantActionDefinition action, OrganizationUserRow? member, Guid? companyId,
        List<(RoleRow Role, Guid? Place)> granted, AssistantActionReview review) => action.Kind switch
        {
            AssistantActionKind.Create => review with { Details = GrantDetails(action, granted, review.Values) },
            AssistantActionKind.Remove => review with { Details = RemovalDetails(action, member!) },
            _ => review with { Current = CurrentRoles(member!, companyId) },
        };

    // Qué va a poder hacer: los permisos de los roles elegidos, con la empresa donde valen, una sola vez cada uno.
    private static string[] GrantDetails(AssistantActionDefinition action, List<(RoleRow Role, Guid? Place)> granted,
        IReadOnlyList<AssistantActionValueView> views)
    {
        var company = views.FirstOrDefault(view => view.Field == CompanyField)?.Label;
        return [.. granted.SelectMany(grant => grant.Role.Permissions.Select(permission => grant.Place is null || company is null
                ? PermissionTexts.Permission(permission)
                : DisplayFormatter.FormatResource(ActionTexts.Part(action, "InCompany"), CultureInfo.CurrentCulture,
                    PermissionTexts.Permission(permission), company)))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.CurrentCulture)];
    }

    // Quitar a quien todavía no aceptó es dejar sin efecto su invitación: no tiene datos ni accesos que perder.
    private static string[] RemovalDetails(AssistantActionDefinition action, OrganizationUserRow member) =>
        MemberActionPolicy.IsInvited(member) ? [ActionTexts.Part(action, "Detail.Invited")]
            : [ActionTexts.Part(action, "Detail"), ActionTexts.Part(action, "Detail.Account")];

    private static AssistantActionValueView[] CurrentRoles(OrganizationUserRow member, Guid? companyId) =>
    [
        .. member.Roles.Select(role => AssistantActionInputs.Chosen(RolesField, role.Id.ToString("D"), RoleTexts.Name(role.Name))),
        .. member.Companies.Where(row => row.CompanyId == companyId).SelectMany(row => row.Roles)
            .Select(role => AssistantActionInputs.Chosen(CompanyRolesField, role.Id.ToString("D"), RoleTexts.Name(role.Name))),
    ];

    /// <summary>
    /// Arma el pedido de la pantalla con lo resuelto (al editar, las operaciones sobre lo que la persona tiene ahora), corre su
    /// validador y la <see cref="OrganizationDelegationPolicy"/> con lo que la ruta da, quita y vuelve a dar, sin guardar.
    /// </summary>
    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var action = resolution.Action;
        var held = await delegation.ReadHeldAsync(cancellationToken);
        OrganizationUserRow? target = null;
        if (action.Target is not null)
        {
            target = await members.FindAsync(resolution.TargetId, cancellationToken);
            if (target is null) return writing ? MemberErrors.NotFound : Invalid(TargetPath, MemberErrors.NotFoundCode);
            if (expectedVersion is { } version && target.Version != version) return RequestErrors.ConcurrencyConflict;
            if (!await CanActOnAsync(held, action, target, cancellationToken))
                return writing ? MemberErrors.HasMorePermissions : Invalid(TargetPath, MemberErrors.HasMorePermissionsCode);
        }
        if (action.Kind == AssistantActionKind.Remove)
            return new AssistantActionSaveRequest(new RemoveOrganizationUserRequest(target!.MemberId, expectedVersion ?? target.Version));

        var companyId = AssistantActionInputs.IdOf(AssistantActionInputs.ResolvedOf(resolution, CompanyField));
        if (companyId is not null && await companies.FindActiveAsync(held, companyId, cancellationToken) is null)
            return writing ? CompanyErrors.NotFound : Invalid(CompanyField, CompanyErrors.NotFoundCode);
        var companyOps = AssistantActionInputs.OpsOf<Guid>(resolution, CompanyRolesField);
        var desired = Desired(target, AssistantActionInputs.OpsOf<Guid>(resolution, RolesField), companyId, companyOps);

        var invite = new InviteOrganizationUserRequest(EmailOf(resolution), [.. desired.Organization], desired.Companies);
        var edit = target is null ? null
            : new UpdateOrganizationUserRequest(target.MemberId, [.. desired.Organization], desired.Companies, expectedVersion ?? target.Version);
        var failure = edit is null
            ? await RequestValidator.ValidateAsync(invite, inviteValidators, cancellationToken)
            : await RequestValidator.ValidateAsync(edit, updateValidators, cancellationToken);
        if (failure is not null) return AssistantActionInputs.OnActionFields(failure, FieldOf);

        // La regla del Guard de la ruta (0061): cada rol que se da, se quita o vuelve, lo tiene quien pide donde se da.
        var changes = OrganizationUserRoleChangePolicy.Decide(MemberActionPolicy.Assignments(target).ToArray(), desired.Keys, key => key,
            target?.Companies.Where(row => row.Status != CompanyMembershipStatus.Active).Select(row => row.CompanyId).ToHashSet() ?? [],
            desired.Companies.Select(row => row.CompanyId).ToArray(), target is null || MemberActionPolicy.IsInvited(target));
        (Guid RoleId, Guid? CompanyId)[] changed = [.. changes.Granted, .. changes.Removed, .. changes.Revived];
        var permissions = await roles.ListPermissionsAsync(changed.Select(row => row.RoleId), cancellationToken);
        if (!OrganizationDelegationPolicy.CanChangeRoles(held,
                changed.Select(row => new RoleGrant(permissions.GetValueOrDefault(row.RoleId) ?? [], row.CompanyId))))
            return writing ? MemberErrors.RolesNotHeld : Invalid(companyOps.Length > 0 ? CompanyRolesField : RolesField, MemberErrors.RolesNotHeldCode);
        return new AssistantActionSaveRequest((object?)edit ?? invite, companyId);
    }

    // Lo que pide la pantalla: sus roles de organización y, por cada empresa activa donde está, los de esa empresa, con las
    // operaciones aplicadas a la de la propuesta.
    private static DesiredRoles Desired(OrganizationUserRow? target, IEnumerable<AssistantActionOp<Guid>> organizationOps, Guid? companyId,
        IEnumerable<AssistantActionOp<Guid>> companyOps)
    {
        var organization = AssistantActionInputs.Apply(target?.Roles.Select(role => role.Id) ?? [], organizationOps);
        var current = target?.Companies
            .Where(row => row.Status == CompanyMembershipStatus.Active && row.CompanyStatus is null or CompanyStatus.Active)
            .ToDictionary(row => row.CompanyId, row => row.Roles.Select(role => role.Id).ToHashSet()) ?? [];
        if (companyId is { } edited) current[edited] = AssistantActionInputs.Apply(current.GetValueOrDefault(edited) ?? [], companyOps);
        InviteCompanyRolesRequest[] byCompany = [.. current.Select(pair => new InviteCompanyRolesRequest(pair.Key, [.. pair.Value]))];
        (Guid RoleId, Guid? CompanyId)[] keys = [.. organization.Select(roleId => (roleId, (Guid?)null)),
            .. current.SelectMany(pair => pair.Value.Select(roleId => (roleId, (Guid?)pair.Key)))];
        return new(organization, byCompany, keys);
    }

    // Sumar busca entre los roles que valen en ese lugar; quitar, solo entre los que la persona tiene ahí. Cada uno, si quien
    // pide lo puede dar ahí. Sin ver los roles, ninguno se resuelve.
    private async Task ResolveRolesAsync(AssistantActionInput input, Guid? companyId, IEnumerable<OrganizationUserRoleRow>? current,
        RoleInputContext context, CancellationToken cancellationToken)
    {
        if (input.Value.ValueKind != JsonValueKind.Array)
        {
            context.Errors[input.Field] = [ValidationError.ErrorCode];
            return;
        }
        if (!RoleActionResolver.CanRead(context.Held))
        {
            context.Errors[input.Field] = [RoleErrors.NotFoundCode];
            return;
        }
        var assigned = (await roles.ListByIdsAsync(current?.Select(role => role.Id) ?? [], cancellationToken)).Values
            .Where(role => FitsPlace(role, companyId)).ToArray();
        var resolved = new List<AssistantActionOp<Guid>>();
        var index = 0;
        foreach (var element in input.Value.EnumerateArray())
        {
            var path = $"{input.Field}[{index++}]";
            if (!AssistantActionInputs.TryReadOp(element, out var op, out var text)
                || (op == AssistantActionInputs.Remove && context.Kind != AssistantActionKind.Edit))
            {
                context.Errors[path] = [ValidationError.ErrorCode];
                continue;
            }
            var candidates = op == AssistantActionInputs.Remove ? assigned
                : context.ForReview && Guid.TryParse(text, out var chosen)
                    ? (await roles.ListByIdsAsync([chosen], cancellationToken)).Values.Where(role => FitsPlace(role, companyId)).ToArray()
                : (await roles.SearchAsync(text, Place(companyId is null, companyId), cancellationToken)).Where(role => FitsPlace(role, companyId)).ToArray();
            if (MatchRole(candidates, text, context) is not { } match)
                context.Errors[path] = [RoleErrors.NotFoundCode];
            else if (!CanGrant(context.Held, match.Item, companyId))
                context.Errors[path] = [MemberErrors.RolesNotHeldCode];
            else
            {
                context.Confirmation.Role(match.Item);
                resolved.Add(new(op, match.Item.Id, match.Doubt));
            }
        }
        var doubt = resolved.Any(item => item.Doubt is not null) ? AssistantActionDoubts.Similar : null;
        context.Values.Add(new(input.Field, input.Value, JsonSerializer.SerializeToElement(resolved, AssistantActionInputs.Json), doubt));
    }

    // En la vista la persona elige de una lista: vale su identificador y no se vuelve a buscar por el nombre.
    private static (RoleRow Item, string? Doubt)? MatchRole(IReadOnlyList<RoleRow> candidates, string text, RoleInputContext context)
    {
        if (context.ForReview && Guid.TryParse(text, out var id))
            return candidates.SingleOrDefault(role => role.Id == id) is { } role ? (role, null) : null;
        return AssistantActionInputs.Match(candidates, RoleActionResolver.Names, text, context.RequireExactReferences);
    }

    // Quitar a un invitado es revocar su invitación, que no pide nada. Lo demás, la regla común de actuar sobre alguien (0061).
    private async Task<bool> CanActOnAsync(PermissionsByPlace held, AssistantActionDefinition action, OrganizationUserRow target,
        CancellationToken cancellationToken) =>
        (action.Kind == AssistantActionKind.Remove && MemberActionPolicy.IsInvited(target))
        || await policy.CanActOnAsync(held, target, cancellationToken);

    // Los roles de un lugar, como los filtra la lista de la pantalla: los de la organización, o los que valen en una empresa.
    private static ListRolesRequest Place(bool organization, Guid? companyId) => organization
        ? new ListRolesRequest { Scope = RoleScopeFilter.Organization }
        : new ListRolesRequest { Scope = RoleScopeFilter.Company, CompanyId = companyId };

    // Dónde vale un rol: sin empresa, en la organización; con una, en esa (RoleAssignment.Check, la regla de la ruta).
    private static bool FitsPlace(RoleRow role, Guid? companyId) => RoleAssignment.Check(role.Scope, role.CompanyId, companyId) is null;

    private static bool CanGrant(PermissionsByPlace held, RoleRow role, Guid? companyId) =>
        OrganizationDelegationPolicy.CanGrantRole(held, role.Permissions, role.Scope == RoleScope.Organization ? null : companyId ?? role.CompanyId);

    private static string? EmailOf(AssistantActionResolution resolution) =>
        AssistantActionInputs.ResolvedOf(resolution, EmailField) is { ValueKind: JsonValueKind.String } email
            ? email.GetString() : null;

    // El pedido nombra los campos del HTTP; la propuesta, los de la pantalla.
    internal static string FieldOf(string property) => property switch
    {
        nameof(InviteOrganizationUserRequest.Email) => EmailField,
        nameof(InviteOrganizationUserRequest.RoleIds) => RolesField,
        _ when property.StartsWith(nameof(InviteOrganizationUserRequest.RoleIds), StringComparison.Ordinal) => RolesField,
        _ when property.StartsWith(nameof(InviteOrganizationUserRequest.Companies), StringComparison.Ordinal) => CompanyRolesField,
        _ => TargetPath,
    };

    private static ValidationError Invalid(string path, string code) => AssistantActionInputs.Invalid(path, code);

    /// <summary>Lo que lee una vez la resolución para cada <c>Choices</c>: lo que tiene quien pide, la acción y dónde anota.</summary>
    private sealed record RoleInputContext(PermissionsByPlace Held, AssistantActionKind Kind, List<AssistantActionResolvedValue> Values,
        Dictionary<string, string[]> Errors, bool RequireExactReferences, bool ForReview)
    {
        internal InvitationPolicy Confirmation { get; } = new();
    }

    // Una futura inclusión o un permiso desconocido también exige pantalla. WithIncluded conserva ambos.
    internal static bool SafeToInvite(IEnumerable<string> permissions) =>
        Permissions.Inclusions.WithIncluded(permissions).All(permission => permission is
            Permissions.Assistant.Use or Permissions.Users.Read or Permissions.Roles.Read or Permissions.Companies.Read or
            Permissions.Company.Members.Read or Permissions.Forms.Read or Permissions.Forms.CatalogsRead or Permissions.Forms.RecordsCreate);

    /// <summary>La resolución y la revisión registran el estado de las mismas filas autorizadas que nombran.</summary>
    private sealed class InvitationPolicy
    {
        internal List<AssistantActionReference> References { get; } = [];
        internal bool NeedsScreen { get; private set; }

        internal void Company(Guid id, uint version)
        {
            References.Add(new("company", id, version));
            NeedsScreen |= version == 0;
        }

        internal void Role(RoleRow role)
        {
            References.Add(new("role", role.Id, role.Version));
            NeedsScreen |= role.Version == 0 || !SafeToInvite(role.Permissions);
        }
    }

    /// <summary>Lo que pide la pantalla: los roles de organización, los de cada empresa y cada par rol y empresa.</summary>
    private sealed record DesiredRoles(HashSet<Guid> Organization, InviteCompanyRolesRequest[] Companies,
        (Guid RoleId, Guid? CompanyId)[] Keys);
}
