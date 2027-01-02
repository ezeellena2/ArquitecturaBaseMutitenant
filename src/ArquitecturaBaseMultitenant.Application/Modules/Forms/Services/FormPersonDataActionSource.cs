using System.Globalization;
using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Las acciones de los datos de las personas (E16, ADR 0068 y pilar 1 de la 0074): definir un dato y cargar los de una persona.
/// Solo lee, con los lectores del módulo y la persona por su nombre (<see cref="MemberActionResolver"/>), y valida armando el
/// mismo pedido que la pantalla, con su validador y las reglas del dato, sin bloqueos: la ruta las vuelve a decidir al guardar.
/// <list type="bullet">
/// <item><c>formpersondata.create@1</c> y <c>formpersondata.edit@1</c> se confirman en el diálogo del dato, con
/// <c>formpersondata.manage</c>. Al crear se proponen el nombre, la clave (<c>code</c>: un campo <c>key</c> no se declara), el
/// tipo y el catálogo a mano activo, que depende del tipo; al editar, los mismos sin la clave, que no cambia, y «Dato activo».
/// Cambiar el tipo o el catálogo de un dato con valores los borra: lo confirma la persona en el diálogo, como siempre, y la
/// propuesta nunca lo confirma. Que un formulario lo use lo sigue diciendo la ruta.</item>
/// <item>El destino de editar es un dato de la organización por su nombre o su clave, también uno dado de baja (se puede
/// reactivar); con varios parecidos vuelve al modelo con <see cref="FormPersonDataErrors.AmbiguousCode"/>.</item>
/// <item><c>formpersondata.values.edit@1</c> se confirma en la pestaña «Datos» de la ficha de la persona, con
/// <c>users.manage</c>. Su destino es la persona, y sus campos salen de los datos activos de la organización
/// (<see cref="AssistantActionDefinition.FieldsFromTarget"/>): cada uno por su clave, que el modelo entiende, uno de texto como
/// <c>Text</c> y uno de catálogo como <c>Record</c>, una opción activa de su fuente por su texto. Un texto vacío lo limpia y lo
/// que no se nombra queda como está. Lo resuelto y lo que muestra la pestaña van por la identidad del dato, como lo lee ella.</item>
/// </list>
/// Elegir por nombre y paginar un catálogo cerrado es de <see cref="AssistantActionInputs"/>, igual para todas las fuentes.
/// </summary>
internal sealed class FormPersonDataActionSource(
    IFormPersonDataReader personData,
    IFormCatalogReader catalogs,
    MemberActionResolver members,
    IEnumerable<IValidator<CreateFormPersonDataRequest>> createValidators,
    IEnumerable<IValidator<UpdateFormPersonDataRequest>> updateValidators,
    IEnumerable<IValidator<UpdateMemberPersonDataRequest>> memberValidators) : IAssistantActionPreparationSource
{
    internal const string NameField = "name";
    internal const string CodeField = "code";
    internal const string TypeField = "type";
    internal const string CatalogField = "catalog";
    internal const string ActiveField = "isActive";

    private const string TargetPath = "target";
    private const string CreateId = "formpersondata.create";
    private const string EditId = "formpersondata.edit";
    internal const string ValuesId = "formpersondata.values.edit";
    private const string Route = "api/organization/forms/person-data";

    private static readonly FormPersonDataType[] Types = [FormPersonDataType.Text, FormPersonDataType.Catalog];

    private static readonly AssistantActionField CatalogInput = new()
    { Name = CatalogField, Type = AssistantActionFieldType.Choice, DependsOn = TypeField };

    public static IReadOnlyList<AssistantActionDefinition> Actions { get; } =
    [
        new()
        {
            Id = CreateId,
            Version = 1,
            Kind = AssistantActionKind.Create,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.PersonDataManage),
            Module = "forms",
            SaveRoute = "POST " + Route,
            Confirmation = AssistantActionConfirmation.Dialog,
            ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp,
                "Los datos de las personas se administran desde el asistente de la app."),
            Screen = "business.forms.person-data",
            Fields =
            [
                NameInput(required: true),
                new() { Name = CodeField, Type = AssistantActionFieldType.Text, Required = true, MaxLength = FormsTextLimits.PersonDataKey },
                TypeInput(required: true),
                CatalogInput,
            ],
        },
        new()
        {
            Id = EditId,
            Version = 1,
            Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.PersonDataManage),
            Module = "forms",
            SaveRoute = "PUT " + Route + "/{id}",
            Confirmation = AssistantActionConfirmation.Dialog,
            ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp,
                "Los datos de las personas se administran desde el asistente de la app."),
            Screen = "business.forms.person-data",
            Target = new("GET " + Route),
            Fields = [NameInput(required: false), TypeInput(required: false), CatalogInput, new() { Name = ActiveField, Type = AssistantActionFieldType.Boolean }],
        },
        new()
        {
            Id = ValuesId,
            Version = 1,
            Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.Users.Manage),
            Module = "forms",
            SaveRoute = "PUT " + Route + "/members/{memberId}",
            Confirmation = AssistantActionConfirmation.Page,
            ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp,
                "Los valores de datos personales se cargan desde la ficha en la app."),
            Screen = "business.users.detail",
            Target = new("GET " + Route + "/members/{memberId}"),
            FieldsFromTarget = true,
        },
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    // Sus textos (Action.formpersondata.*) son del módulo y se van con él.
    public ResourceManager Texts => FormsTexts.ResourceManager;

    /// <summary>
    /// Los dos tipos, o los catálogos a mano activos, como los ofrece el diálogo: de a una página del lector, con su búsqueda. Uno
    /// de texto no lleva catálogo. Cargar los datos de una persona no tiene un <c>Choice</c>.
    /// </summary>
    public async Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var page = Math.Max(PagedRequest.DefaultPage, request.Page);
        if (request.Action.Id == ValuesId || request.Field is not (TypeField or CatalogField)) return Invalid(request.Field, ValidationError.ErrorCode);
        if (request.Field == TypeField)
            return AssistantActionInputs.PageOf(Types.Select(type => new AssistantActionChoiceRow(type.ToString(), TypeLabel(request.Action, type))),
                request.Search, page);
        if (AssistantActionInputs.IsWritten(request.DependsOnValue) && TypeNamed(request.Action, request.DependsOnValue) is { Item: FormPersonDataType.Text })
            return new PagedResult<AssistantActionChoiceRow>([], page, AssistantActionLimits.ChoicesPerPage, 0);
        var found = await personData.ListCatalogsAsync(new ListFormPersonDataLookupsRequest
        {
            Search = AssistantActionInputs.IsWritten(request.Search) ? AssistantActionInputs.SearchOf(request.Search) : null,
            Page = page,
            PageSize = AssistantActionLimits.ChoicesPerPage,
        }, cancellationToken);
        return found.Map(catalog => new AssistantActionChoiceRow(catalog.Id.ToString("D"), catalog.Name));
    }

    /// <summary>
    /// Los campos de la persona destino: un campo por cada dato activo de la organización, en su orden y por su clave. Una persona
    /// que no está, o varias parecidas, vuelve al modelo con su código.
    /// </summary>
    public async Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Id != ValuesId) return ContractErrors.NotImplemented;
        var member = await members.MatchAsync(target, cancellationToken);
        if (member.IsFailure) return member.Error;
        return Result.Success<IReadOnlyList<AssistantActionField>>([.. (await personData.ListActiveAsync(cancellationToken)).Select(ValueInput)]);
    }

    public Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft.Action.Id == ValuesId ? ResolveValuesAsync(draft, cancellationToken) : ResolveDataAsync(draft, cancellationToken);
    }

    /// <summary>
    /// Vuelve a leer por id el dato o la persona, el catálogo y cada opción: lo que ya no está, un catálogo que ya no es a mano y
    /// activo, un dato que ya no está activo o una opción que ya no se puede elegir es <c>NotFound</c>.
    /// </summary>
    public Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        return resolution.Action.Id == ValuesId ? ReviewValuesAsync(resolution, cancellationToken) : ReviewDataAsync(resolution, cancellationToken);
    }

    /// <summary>
    /// Arma el pedido de la pantalla con lo resuelto y lo que hay ahora, corre su validador y las reglas que decide la ruta
    /// (la clave, el catálogo, el tope de activos, el nombre y la clave repetidos, el valor de cada dato), sin guardar.
    /// </summary>
    Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        return resolution.Action.Id == ValuesId ? PrepareValuesAsync(resolution, writing, cancellationToken)
            : PrepareDataAsync(resolution, expectedVersion, writing, cancellationToken);
    }

    private async Task<Result<AssistantActionResolution>> ResolveDataAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        var action = draft.Action;
        // Crear no tiene destino; editar busca el dato por su nombre o su clave.
        var found = action.Target is null ? null : await MatchTargetAsync(draft.Target, cancellationToken);
        if (found is { IsFailure: true }) return Invalid(TargetPath, found.Error.Code);
        var target = found?.Value;

        var inputs = draft.Values.ToDictionary(value => value.Field, StringComparer.Ordinal);
        var values = new List<AssistantActionResolvedValue>();
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        ResolveText(inputs, NameField, values, errors);
        if (action.Id == CreateId) ResolveText(inputs, CodeField, values, errors);

        // Al editar vale el tipo del dato si no se propone otro.
        var type = target?.Type;
        if (inputs.TryGetValue(TypeField, out var typeInput))
        {
            if (typeInput.Value.ValueKind != JsonValueKind.String || TypeNamed(action, typeInput.Value.GetString()!) is not { } named)
                errors[TypeField] = [ValidationError.ErrorCode];
            else
            {
                type = named.Item;
                values.Add(new(TypeField, typeInput.Value, JsonSerializer.SerializeToElement(named.Item.ToString()), named.Doubt));
            }
        }

        // El catálogo depende del tipo: uno de texto no lo lleva.
        if (inputs.TryGetValue(CatalogField, out var catalogInput))
        {
            var catalog = type == FormPersonDataType.Catalog && catalogInput.Value.ValueKind == JsonValueKind.String
                ? await CatalogNamedAsync(catalogInput.Value.GetString(), cancellationToken)
                : null;
            if (catalog is not { } chosen) errors[CatalogField] = [FormPersonDataErrors.SourceInvalidCode];
            else values.Add(new(CatalogField, catalogInput.Value, JsonSerializer.SerializeToElement(chosen.Item.Id.ToString("D")), chosen.Doubt));
        }

        if (action.Id == EditId && inputs.TryGetValue(ActiveField, out var active))
        {
            if (active.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) errors[ActiveField] = [ValidationError.ErrorCode];
            else values.Add(new(ActiveField, active.Value, active.Value, null));
        }

        if (errors.Count > 0) return new ValidationError(errors);
        var resolution = new AssistantActionResolution(action, target?.Id, target?.Version, values);
        var references = await DefinitionReferencesAsync(resolution, cancellationToken);
        return resolution with { NeedsScreen = references is null || ChangesData(target, resolution), References = references ?? [] };
    }

    private static bool ChangesData(FormPersonDataRow? target, AssistantActionResolution resolution) =>
        target is not null && (target.IsActive && AssistantActionInputs.ResolvedOf(resolution, ActiveField) is { ValueKind: JsonValueKind.False }
            || TypeOf(AssistantActionInputs.ResolvedOf(resolution, TypeField)) is { } type && type != target.Type
            || AssistantActionInputs.IdOf(AssistantActionInputs.ResolvedOf(resolution, CatalogField)) is { } id && id != target.CatalogId);

    private Task<IReadOnlyList<AssistantActionReference>?> DefinitionReferencesAsync(AssistantActionResolution resolution, CancellationToken ct) =>
        CatalogReferencesAsync(AssistantActionInputs.IdOf(AssistantActionInputs.ResolvedOf(resolution, CatalogField)) is { } id ? [id] : [], ct);

    private async Task<IReadOnlyList<AssistantActionReference>?> CatalogReferencesAsync(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var rows = await catalogs.ListEntryCatalogsAsync(ids, ct);
        if (rows.Count != ids.Length || rows.Any(row => row.Catalog is not { Source: FormCatalogSource.Manual, IsActive: true }))
            return null;
        return [.. rows.Select(row => new AssistantActionReference("catalog", row.Catalog.Id, row.Catalog.Version))];
    }

    private async Task<Result<AssistantActionReview>> ReviewDataAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        var action = resolution.Action;
        var data = action.Target is null ? null : await FindTargetAsync(resolution.TargetId, cancellationToken);
        if (action.Target is not null && data is null) return FormPersonDataErrors.NotFound;
        AssistantActionTargetView? target = data is null ? null : new(data.Id, data.Name, data.Version);

        var views = new List<AssistantActionValueView>();
        foreach (var value in resolution.Values)
        {
            switch (value.Field)
            {
                case NameField or CodeField or ActiveField:
                    views.Add(new(value.Field, value.Resolved ?? value.Written, null, value.Doubt));
                    break;
                case TypeField:
                    if (TypeOf(value.Resolved) is not { } type) return FormPersonDataErrors.NotFound;
                    views.Add(new(TypeField, JsonSerializer.SerializeToElement(type.ToString()), TypeLabel(action, type), value.Doubt));
                    break;
                case CatalogField:
                    if (await UsableSourceAsync(AssistantActionInputs.IdOf(value.Resolved), cancellationToken) is not { } source)
                        return FormPersonDataErrors.NotFound;
                    views.Add(new(CatalogField, JsonSerializer.SerializeToElement(source.Id.ToString("D")), source.Name, value.Doubt));
                    break;
            }
        }
        var references = await DefinitionReferencesAsync(resolution, cancellationToken);
        return new AssistantActionReview(target, [.. views.Select(view => view with { Before = Before(action, data, view.Field) })])
        { NeedsScreen = references is null || ChangesData(data, resolution), References = references ?? [] };
    }

    private static string? Before(AssistantActionDefinition action, FormPersonDataRow? data, string field) => data is null ? null : field switch
    {
        NameField => data.Name,
        TypeField => TypeLabel(action, data.Type),
        CatalogField => data.CatalogName,
        ActiveField => FormsTexts.Get(data.IsActive ? "Report.form_catalogs@1.Value.status.Active" : "Report.form_catalogs@1.Value.status.Inactive"),
        _ => null,
    };

    private async Task<Result<AssistantActionSaveRequest>> PrepareDataAsync(AssistantActionResolution resolution, uint? expectedVersion,
        bool writing, CancellationToken cancellationToken)
    {
        FormPersonDataRow? target = null;
        if (resolution.Action.Target is not null)
        {
            target = await FindTargetAsync(resolution.TargetId, cancellationToken);
            if (target is null) return writing ? FormPersonDataErrors.NotFound : Invalid(TargetPath, FormPersonDataErrors.NotFoundCode);
            if (expectedVersion is { } version && target.Version != version) return RequestErrors.ConcurrencyConflict;
        }

        var desired = DesiredOf(resolution, target);
        var create = new CreateFormPersonDataRequest(desired.Name, desired.Code, desired.Type, desired.CatalogId);
        // Borrar valores al cambiar el tipo se confirma solo en la pantalla: el guardado del servidor nunca lo da por confirmado.
        var update = target is null ? null : new UpdateFormPersonDataRequest(target.Id, desired.Name, desired.Type, desired.CatalogId, desired.IsActive,
            resolution.BaseVersion ?? target.Version, null);
        var failure = update is null
            ? await RequestValidator.ValidateAsync(create, createValidators, cancellationToken)
            : await RequestValidator.ValidateAsync(update, updateValidators, cancellationToken);
        if (failure is not null) return AssistantActionInputs.OnActionFields(failure, FieldOfProperty);
        var allowed = await CheckSourceAsync(target, desired, cancellationToken) ?? await CheckIdentityAsync(target, desired, cancellationToken);
        return allowed is null ? new AssistantActionSaveRequest((object?)update ?? create) : allowed;
    }

    // Lo propuesto sobre lo que hay ahora: lo que no se nombra queda como está.
    private static DesiredData DesiredOf(AssistantActionResolution resolution, FormPersonDataRow? target)
    {
        var type = TypeOf(AssistantActionInputs.ResolvedOf(resolution, TypeField)) ?? target?.Type;
        // Sin un catálogo propuesto queda el del dato, salvo que pase a ser de texto.
        var catalogId = AssistantActionInputs.IdOf(AssistantActionInputs.ResolvedOf(resolution, CatalogField))
            ?? (type == FormPersonDataType.Catalog ? target?.CatalogId : null);
        var isActive = AssistantActionInputs.ResolvedOf(resolution, ActiveField) is { ValueKind: JsonValueKind.True or JsonValueKind.False } active
            ? active.GetBoolean()
            : target?.IsActive ?? true;
        return new(TextOf(resolution, NameField) ?? target?.Name, TextOf(resolution, CodeField), type, catalogId, isActive);
    }

    // Las reglas del dato (FormPersonDataDefinition y su editor) con lo que se lee ahora: el catálogo va con el tipo y es a mano y
    // activo, y los activos tienen un tope.
    private async Task<Error?> CheckSourceAsync(FormPersonDataRow? target, DesiredData desired, CancellationToken ct)
    {
        if (desired.Type == FormPersonDataType.Catalog != desired.CatalogId is not null) return Invalid(CatalogField, FormPersonDataErrors.SourceInvalidCode);
        if (desired.CatalogId is { } source && (target is null || desired.IsActive || source != target.CatalogId)
            && await UsableSourceAsync(source, ct) is null)
            return Invalid(CatalogField, FormPersonDataErrors.SourceInvalidCode);
        return desired.IsActive && target is not { IsActive: true }
            && (await personData.ListActiveAsync(ct)).Count >= FormPersonDataDefinition.MaxActive ? FormPersonDataErrors.TooMany : null;
    }

    // La clave nace del nombre si no se escribe, y nada se repite, tampoco con un dato dado de baja.
    private async Task<Error?> CheckIdentityAsync(FormPersonDataRow? target, DesiredData desired, CancellationToken ct)
    {
        var name = desired.Name!.Trim();
        var key = target?.Key ?? desired.Code ?? FormCatalogField.KeyFromName(name);
        if (target is null && !FormCatalogField.IsValidKey(key)) return Invalid(CodeField, FormPersonDataErrors.KeyInvalidCode);
        var normalized = IdentifierNormalizer.NormalizeKey(name);
        if ((await SearchAsync(name, ct)).Any(row => row.Id != target?.Id
                && string.Equals(IdentifierNormalizer.NormalizeKey(row.Name), normalized, StringComparison.Ordinal)))
            return Invalid(NameField, FormPersonDataErrors.NameDuplicateCode);
        return target is null && (await SearchAsync(key, ct)).Any(row => string.Equals(row.Key, key, StringComparison.Ordinal))
            ? Invalid(CodeField, FormPersonDataErrors.KeyDuplicateCode) : null;
    }

    // Cada valor por la clave del dato, como lo escribe el modelo: un texto limpio, la opción activa de su fuente que nombra por su
    // texto (con su duda si hay varias parecidas) o vacío, que lo limpia. Se resuelve por la identidad del dato.
    private async Task<Result<AssistantActionResolution>> ResolveValuesAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        var member = await members.MatchAsync(draft.Target, cancellationToken);
        if (member.IsFailure) return Invalid(TargetPath, member.Error.Code);
        var active = await personData.ListActiveAsync(cancellationToken);
        var byKey = active.ToDictionary(data => data.Key, StringComparer.Ordinal);

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var values = new List<AssistantActionResolvedValue>();
        foreach (var input in draft.Values)
        {
            if (!byKey.TryGetValue(input.Field, out var data) || input.Value.ValueKind != JsonValueKind.String)
            {
                errors[input.Field] = [FormPersonDataErrors.ValueInvalidCode];
                continue;
            }

            var text = TextNormalizer.Clean(input.Value.GetString());
            if (text is null) values.Add(new(FieldOf(data), input.Value, Cleared, null));
            else if (data.Type == FormPersonDataType.Text && text.Length <= FormsTextLimits.PersonDataText)
                values.Add(new(FieldOf(data), input.Value, JsonSerializer.SerializeToElement(text), null));
            else if (data is { Type: FormPersonDataType.Catalog, CatalogId: { } catalogId }
                     && await OptionNamedAsync(catalogId, text, cancellationToken) is { } option)
                values.Add(new(FieldOf(data), input.Value, JsonSerializer.SerializeToElement(option.Item.Id.ToString("D")), option.Doubt));
            else errors[input.Field] = [FormPersonDataErrors.ValueInvalidCode];
        }

        if (errors.Count > 0) return new ValidationError(errors);
        // La versión de la fila de la persona; sin fila todavía, null, como la manda la pestaña.
        var current = await personData.FindMemberAsync(member.Value.MemberId, active, cancellationToken);
        if (current is null) return Invalid(TargetPath, FormPersonDataErrors.MemberNotFoundCode);
        var resolution = new AssistantActionResolution(draft.Action, member.Value.MemberId, current.Version, values);
        var check = await CheckValuesAsync(ProposedValues(resolution, active).Values, current, cancellationToken);
        return MemberActionResolver.WithSubject(resolution with { NeedsScreen = check.NeedsScreen, References = check.References }, member.Value);
    }

    private async Task<(bool NeedsScreen, IReadOnlyList<AssistantActionReference> References)> CheckValuesAsync(
        IReadOnlyList<ProposedValue> values, FormMemberPersonDataResponse current, CancellationToken ct)
    {
        var clears = values.Any(value => value.Value is null && current.Values.ContainsKey(value.Data.Id));
        var references = await CatalogReferencesAsync([.. values.Where(value => value.Value is not null && value.Data.CatalogId.HasValue)
            .Select(value => value.Data.CatalogId!.Value).Distinct()], ct);
        var definitions = values.Select(value => new AssistantActionReference("personData", value.Data.Id, value.Data.Version)).Distinct();
        return (clears || values.Count > AssistantActionLimits.MaxChatFields || references is null, [.. definitions, .. (references ?? [])]);
    }

    // La persona como está ahora (con la versión de su fila, 0 si todavía no tiene) y cada valor como lo muestra la pestaña: el
    // texto, o la identidad de la opción con su texto.
    private async Task<Result<AssistantActionReview>> ReviewValuesAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        if (await members.FindAsync(resolution.TargetId, cancellationToken) is not { } member) return FormPersonDataErrors.MemberNotFound;
        var active = await personData.ListActiveAsync(cancellationToken);
        if (await personData.FindMemberAsync(member.MemberId, active, cancellationToken) is not { } current) return FormPersonDataErrors.MemberNotFound;
        var proposed = ProposedValues(resolution, active);
        if (proposed.Failed is not null) return FormPersonDataErrors.NotFound;

        var options = await OptionsAsync(proposed.Values, cancellationToken);
        var views = new List<AssistantActionValueView>();
        foreach (var item in proposed.Values)
        {
            var field = FieldOf(item.Data);
            if (item.Value is null) views.Add(new(field, Cleared, null, item.Doubt));
            else if (item.Data.Type == FormPersonDataType.Text) views.Add(new(field, JsonSerializer.SerializeToElement(item.Value), null, item.Doubt));
            else if (Offered(item, options, current) is { } option)
                views.Add(new(field, JsonSerializer.SerializeToElement(item.Value), option.Text, item.Doubt));
            else return FormPersonDataErrors.NotFound;
            views[^1] = views[^1] with
            {
                FieldName = item.Data.Name,
                Before = current.Values.TryGetValue(item.Data.Id, out var existing) ? existing.Label : FormsTexts.Get("Proposal.Empty"),
            };
        }
        var check = await CheckValuesAsync(proposed.Values, current, cancellationToken);
        return new AssistantActionReview(MemberActionResolver.TargetOf(member, current.Version ?? 0), views)
        { NeedsScreen = check.NeedsScreen, References = check.References, RequiresWriteGuard = true };
    }

    // Arma el pedido de la pestaña (el cambio por la identidad de cada dato y la versión que mostró la propuesta), corre su
    // validador y la regla de FormPersonDataValueEditor: una opción nueva es una activa de la fuente; la que ya tenía se conserva.
    private async Task<Result<AssistantActionSaveRequest>> PrepareValuesAsync(AssistantActionResolution resolution, bool writing,
        CancellationToken cancellationToken)
    {
        if (await members.FindAsync(resolution.TargetId, cancellationToken) is not { } member)
            return writing ? FormPersonDataErrors.MemberNotFound : Invalid(TargetPath, FormPersonDataErrors.MemberNotFoundCode);
        var active = await personData.ListActiveAsync(cancellationToken);
        if (await personData.FindMemberAsync(member.MemberId, active, cancellationToken) is not { } current)
            return writing ? FormPersonDataErrors.MemberNotFound : Invalid(TargetPath, FormPersonDataErrors.MemberNotFoundCode);
        // Sin fila todavía, la versión es null: otra primera carga en el medio también es un conflicto.
        if (writing && current.Version != resolution.BaseVersion) return RequestErrors.ConcurrencyConflict;
        var proposed = ProposedValues(resolution, active);
        if (proposed.Failed is { } failed) return Invalid(failed, FormPersonDataErrors.ValueInvalidCode);

        var request = new UpdateMemberPersonDataRequest(member.MemberId,
            proposed.Values.ToDictionary(item => item.Data.Id, item => item.Value), resolution.BaseVersion);
        var failure = await RequestValidator.ValidateAsync(request, memberValidators, cancellationToken);
        if (failure is not null) return AssistantActionInputs.OnActionFields(failure, _ => TargetPath);

        var options = await OptionsAsync(proposed.Values, cancellationToken);
        var refused = proposed.Values.FirstOrDefault(item => item is { Value: not null, Data.Type: FormPersonDataType.Catalog }
            && Offered(item, options, current) is null);
        return refused is null ? new AssistantActionSaveRequest(request) : Invalid(refused.Data.Key, FormPersonDataErrors.ValueInvalidCode);
    }

    // Lo resuelto, por la identidad de cada dato activo; uno que ya no está activo, o un valor que ya no es de su tipo, falla con el
    // campo que lo nombra.
    private static (IReadOnlyList<ProposedValue> Values, string? Failed) ProposedValues(AssistantActionResolution resolution,
        IReadOnlyList<FormPersonDataActiveRow> active)
    {
        var byId = active.ToDictionary(data => data.Id);
        var proposed = new List<ProposedValue>();
        foreach (var value in resolution.Values)
        {
            if (!Guid.TryParse(value.Field, out var id) || !byId.TryGetValue(id, out var data)) return (Array.Empty<ProposedValue>(), value.Field);
            var text = value.Resolved is { ValueKind: JsonValueKind.String } resolved ? resolved.GetString() : null;
            var fits = text is null || (data.Type == FormPersonDataType.Text
                ? text.Length <= FormsTextLimits.PersonDataText
                : Guid.TryParse(text, out _));
            if (!fits) return (Array.Empty<ProposedValue>(), data.Key);
            proposed.Add(new(data, text, value.Doubt));
        }
        return (proposed, null);
    }

    // Las opciones que nombra la propuesta, de una consulta por fuente: hasta un dato de catálogo por cada dato activo.
    private async Task<Dictionary<Guid, FormCatalogOptionRow>> OptionsAsync(IReadOnlyList<ProposedValue> proposed,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, FormCatalogOptionRow>();
        foreach (var source in proposed.Where(item => item is { Value: not null, Data: { Type: FormPersonDataType.Catalog, CatalogId: not null } })
                     .GroupBy(item => item.Data.CatalogId!.Value))
        {
            Guid[] ids = [.. source.Select(item => Guid.Parse(item.Value!)).Distinct()];
            foreach (var option in await catalogs.ListOptionsByIdsAsync(source.Key, ids, cancellationToken)) found[option.Id] = option;
        }
        return found;
    }

    // Una opción de la fuente del dato que se puede dejar: activa, o la que la persona ya tenía, que se conserva aunque esté de baja.
    private static FormCatalogOptionRow? Offered(ProposedValue item, Dictionary<Guid, FormCatalogOptionRow> options, FormMemberPersonDataResponse current) =>
        options.TryGetValue(Guid.Parse(item.Value!), out var option)
            && (option.IsActive || (current.Values.TryGetValue(item.Data.Id, out var kept) && string.Equals(kept.Value, item.Value, StringComparison.Ordinal)))
            ? option : null;

    private async Task<(FormPersonDataChoiceRow Item, string? Doubt)?> OptionNamedAsync(Guid catalogId, string text, CancellationToken cancellationToken)
    {
        if (!AssistantActionInputs.IsWritten(text)) return null;
        var found = await personData.ListChoicesAsync(catalogId, new ListFormPersonDataLookupsRequest
        {
            Search = AssistantActionInputs.SearchOf(text),
            PageSize = AssistantActionLimits.Candidates,
        }, cancellationToken);
        return AssistantActionInputs.Match(found.Items, option => [option.Text], text);
    }

    private async Task<(FormPersonDataCatalogRow Item, string? Doubt)?> CatalogNamedAsync(string? text, CancellationToken cancellationToken)
    {
        if (!AssistantActionInputs.IsWritten(text)) return null;
        var found = await personData.ListCatalogsAsync(new ListFormPersonDataLookupsRequest
        {
            Search = AssistantActionInputs.SearchOf(text),
            PageSize = AssistantActionLimits.Candidates,
        }, cancellationToken);
        return AssistantActionInputs.Match(found.Items, catalog => [catalog.Name], text);
    }

    // El dato por su nombre o su clave, entre todos los de la organización; igual gana y, si no hay, uno solo parecido.
    private async Task<Result<FormPersonDataRow>> MatchTargetAsync(string? text, CancellationToken cancellationToken)
    {
        if (!AssistantActionInputs.IsWritten(text)) return FormPersonDataErrors.NotFound;
        var found = await SearchAsync(text, cancellationToken);
        var exact = found.Where(data => AssistantActionInputs.Same(data.Name, text) || AssistantActionInputs.Same(data.Key, text)).ToArray();
        var candidates = exact.Length > 0 ? exact : found.Where(data => AssistantActionInputs.Contains(data.Name, text)).ToArray();
        return candidates.Length switch
        {
            0 => FormPersonDataErrors.NotFound,
            1 => candidates[0],
            // Con varios datos parecidos no se elige uno: el modelo pregunta cuál.
            _ => FormPersonDataErrors.Ambiguous,
        };
    }

    // Los datos de la organización, también los dados de baja, que encuentra la búsqueda del listado por el nombre o la clave.
    private async Task<IReadOnlyList<FormPersonDataRow>> SearchAsync(string text, CancellationToken cancellationToken) =>
        (await personData.ListAsync(new ListFormPersonDataRequest
        {
            Search = AssistantActionInputs.SearchOf(text),
            PageSize = AssistantActionLimits.Candidates,
        }, cancellationToken)).Items;

    private async Task<FormPersonDataRow?> FindTargetAsync(Guid? personDataId, CancellationToken cancellationToken) =>
        personDataId is { } id ? await personData.FindAsync(id, cancellationToken) : null;

    // El catálogo de un dato: a mano y activo, de la organización (la regla del editor del dato).
    private async Task<FormCatalogFieldSourceRow?> UsableSourceAsync(Guid? catalogId, CancellationToken cancellationToken) =>
        catalogId is { } id && await catalogs.ListFieldSourcesAsync([id], cancellationToken) is [{ Source: FormCatalogSource.Manual, IsActive: true } source]
            ? source : null;

    private static void ResolveText(Dictionary<string, AssistantActionInput> inputs, string field, List<AssistantActionResolvedValue> values,
        Dictionary<string, string[]> errors)
    {
        if (!inputs.TryGetValue(field, out var input)) return;
        if (input.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(input.Value.GetString())) errors[field] = [ValidationError.ErrorCode];
        else values.Add(new(field, input.Value, JsonSerializer.SerializeToElement(input.Value.GetString()!.Trim()), null));
    }

    // Un tipo se nombra como lo muestra el diálogo, en el idioma de la persona o en el de los recursos, o por su valor.
    private static (FormPersonDataType Item, string? Doubt)? TypeNamed(AssistantActionDefinition action, string text) =>
        AssistantActionInputs.Match(Types, type => new[]
        {
            TypeLabel(action, type), TypeLabelIn(action, type, CultureInfo.InvariantCulture), type.ToString(),
        }.Distinct(StringComparer.Ordinal), text);

    private static string TypeLabel(AssistantActionDefinition action, FormPersonDataType type) =>
        TypeLabelIn(action, type, CultureInfo.CurrentUICulture);

    private static string TypeLabelIn(AssistantActionDefinition action, FormPersonDataType type, CultureInfo culture) =>
        FormsTexts.ResourceManager.GetString(ActionTexts.OptionKey(action, TypeField, type.ToString()), culture) ?? type.ToString();

    private static FormPersonDataType? TypeOf(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.String } text && Enum.TryParse<FormPersonDataType>(text.GetString(), out var type) && Types.Contains(type)
            ? type : null;

    private static string? TextOf(AssistantActionResolution resolution, string field) =>
        AssistantActionInputs.ResolvedOf(resolution, field) is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

    // Un dato de la persona como campo: su clave, uno de texto con el tope de su valor y uno de catálogo, como un registro.
    private static AssistantActionField ValueInput(FormPersonDataActiveRow data) => data.Type == FormPersonDataType.Text
        ? new() { Name = data.Key, Type = AssistantActionFieldType.Text, MaxLength = FormsTextLimits.PersonDataText }
        : new() { Name = data.Key, Type = AssistantActionFieldType.Record };

    private static string FieldOf(FormPersonDataActiveRow data) => data.Id.ToString("D");

    private static AssistantActionField NameInput(bool required) => new()
    { Name = NameField, Type = AssistantActionFieldType.Text, Required = required, MaxLength = FormsTextLimits.PersonDataName };

    private static AssistantActionField TypeInput(bool required) => new()
    { Name = TypeField, Type = AssistantActionFieldType.Choice, Required = required };

    // Un valor que se limpia: así lo muestra la pestaña y así lo manda.
    private static JsonElement Cleared => JsonSerializer.SerializeToElement<string?>(null);

    // El pedido nombra los campos del HTTP; la propuesta, los del diálogo.
    private static string FieldOfProperty(string property) => property switch
    {
        nameof(CreateFormPersonDataRequest.Name) => NameField,
        nameof(CreateFormPersonDataRequest.Key) => CodeField,
        nameof(CreateFormPersonDataRequest.Type) => TypeField,
        nameof(CreateFormPersonDataRequest.CatalogId) => CatalogField,
        nameof(UpdateFormPersonDataRequest.IsActive) => ActiveField,
        _ => TargetPath,
    };

    private static ValidationError Invalid(string path, string code) => AssistantActionInputs.Invalid(path, code);

    /// <summary>Cómo tiene que quedar el dato.</summary>
    private sealed record DesiredData(string? Name, string? Code, FormPersonDataType? Type, Guid? CatalogId, bool IsActive);

    /// <summary>Un valor propuesto de una persona: el dato activo, el texto o la identidad de la opción (null lo limpia) y su duda.</summary>
    private sealed record ProposedValue(FormPersonDataActiveRow Data, string? Value, string? Doubt);
}
