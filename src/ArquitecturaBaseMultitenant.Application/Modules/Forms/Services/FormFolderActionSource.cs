using System.Globalization;
using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Acciones del Asistente y MCP para administrar carpetas de formularios y catálogos (E26, B6): crear, editar, mover,
/// borrar, asignar formularios a una carpeta y asignar carpetas a un formulario o catálogo. Solo lee y valida sin escribir.
/// Una carpeta se nombra por su nombre, como «Padre / Subcarpeta» o por su identificador. El destino nunca se elige entre varios
/// parecidos: vuelve al modelo para que pregunte.
/// </summary>
internal sealed class FormFolderActionSource(
    IFormFolderReader folders,
    IFormReader forms,
    IFormCatalogReader catalogs,
    IEnumerable<IValidator<CreateFormFolderRequest>> createValidators,
    IEnumerable<IValidator<UpdateFormFolderRequest>> updateValidators,
    IEnumerable<IValidator<MoveFormFolderRequest>> moveValidators,
    IEnumerable<IValidator<UpdateFormFolderFormsRequest>> folderFormsValidators,
    IEnumerable<IValidator<UpdateAssignedFoldersRequest>> assignedFoldersValidators) : IAssistantActionPreparationSource
{
    internal const string CreateId = "formfolders.create";
    internal const string EditId = "formfolders.edit";
    internal const string MoveId = "formfolders.move";
    internal const string RemoveId = "formfolders.remove";
    internal const string FolderFormsId = "formfolders.forms.assign";
    internal const string FormFoldersId = "forms.folders.assign";
    internal const string CatalogFoldersId = "formcatalogs.folders.assign";

    internal const string NameField = "name";
    internal const string ParentFolderField = "parentFolder";
    internal const string IconField = "icon";
    internal const string FormsField = "forms";
    internal const string FoldersField = "folders";

    private const string TargetField = "target";
    private const string Module = "forms";
    private const string TopLevelText = "Action.formfolders.TopLevel";
    private const string RemovalText = "Action." + RemoveId + "@1.";

    // El primer nivel no tiene identificador: la pantalla lo recibe como un destino sin valor, con su nombre.
    private static readonly JsonElement NoParent = JsonSerializer.SerializeToElement<object?>(null);

    private static readonly AssistantActionField NameInput = new()
    { Name = NameField, Type = AssistantActionFieldType.Text, Required = true, MaxLength = FormsTextLimits.FolderName };

    private static readonly AssistantActionField IconInput = new()
    { Name = IconField, Type = AssistantActionFieldType.Text, MaxLength = FormsTextLimits.FolderIcon };

    private static readonly AssistantActionField ParentInput = new()
    { Name = ParentFolderField, Type = AssistantActionFieldType.Choice };

    private static readonly AssistantActionTarget FolderTarget = new("GET api/organization/forms/folders/{id}");
    private static readonly AssistantActionTarget FormTarget = new("GET api/organization/forms/{id}");
    private static readonly AssistantActionTarget CatalogTarget = new("GET api/organization/forms/catalogs/{id}");

    public static IReadOnlyList<AssistantActionDefinition> Actions { get; } =
    [
        new()
        {
            Id = CreateId, HasView = true, Version = 1, Kind = AssistantActionKind.Create,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.Manage),
            Module = Module, SaveRoute = "POST api/organization/forms/folders",
            Confirmation = AssistantActionConfirmation.Dialog, ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization, Screen = "business.forms",
            Fields = [NameInput, ParentInput, IconInput],
        },
        new()
        {
            Id = EditId, HasView = true, Version = 1, Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.Manage),
            Module = Module, SaveRoute = "PUT api/organization/forms/folders/{id}",
            Confirmation = AssistantActionConfirmation.Dialog, ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization, Screen = "business.forms",
            Target = FolderTarget, Fields = [NameInput, IconInput],
        },
        new()
        {
            Id = MoveId, HasView = true, Version = 1, Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.Manage),
            Module = Module, SaveRoute = "PUT api/organization/forms/folders/{id}/parent",
            Confirmation = AssistantActionConfirmation.Dialog, ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization, Screen = "business.forms",
            Target = FolderTarget, Fields = [ParentInput, IconInput],
        },
        new()
        {
            Id = RemoveId, HasView = true, Version = 1, Kind = AssistantActionKind.Remove,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.Manage),
            Module = Module, SaveRoute = "DELETE api/organization/forms/folders/{id}",
            Confirmation = AssistantActionConfirmation.RemoveConfirmation, ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization, Screen = "business.forms",
            Target = FolderTarget,
        },
        new()
        {
            Id = FolderFormsId, HasView = true, Version = 1, Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.Manage),
            Module = Module, SaveRoute = "PUT api/organization/forms/folders/{id}/forms",
            Confirmation = AssistantActionConfirmation.Dialog, ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization, Screen = "business.forms",
            Target = FolderTarget,
            Fields = [new() { Name = FormsField, Type = AssistantActionFieldType.Choices, Required = true, MaxItems = FormFolderLimits.MaxBatchFormIds }],
        },
        new()
        {
            Id = FormFoldersId, HasView = true, Version = 1, Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.Manage),
            Module = Module, SaveRoute = "PUT api/organization/forms/{id}/folders",
            Confirmation = AssistantActionConfirmation.Dialog, ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization, Screen = "business.forms",
            Target = FormTarget,
            Fields = [new() { Name = FoldersField, Type = AssistantActionFieldType.Choices, Required = true, MaxItems = FormFolderLimits.MaxFoldersPerOrganization }],
        },
        new()
        {
            Id = CatalogFoldersId, HasView = true, Version = 1, Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.CatalogsManage),
            Module = Module, SaveRoute = "PUT api/organization/forms/catalogs/{id}/folders",
            Confirmation = AssistantActionConfirmation.Dialog, ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization, Screen = "business.forms.catalogs.detail",
            Target = CatalogTarget,
            Fields = [new() { Name = FoldersField, Type = AssistantActionFieldType.Choices, Required = true, MaxItems = FormFolderLimits.MaxFoldersPerOrganization }],
        },
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    public ResourceManager Texts => FormsTexts.ResourceManager;

    public async Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(
        AssistantActionChoiceRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Field == ParentFolderField)
        {
            var all = await folders.ListAllMetaAsync(ct);
            var roots = all.Where(folder => folder.ParentFolderId is null)
                .Select(folder => new AssistantActionChoiceRow(folder.Id.ToString("D"), folder.Name));
            return AssistantActionInputs.PageOf(roots, request.Search, request.Page);
        }

        if (request.Field == FoldersField)
        {
            var all = await folders.ListAllMetaAsync(ct);
            var byId = all.ToDictionary(folder => folder.Id);
            var rows = all.Select(folder => new AssistantActionChoiceRow(folder.Id.ToString("D"), FolderLabel(folder, byId)));
            return AssistantActionInputs.PageOf(rows, request.Search, request.Page);
        }

        if (request.Field == FormsField)
        {
            var page = await forms.ListAsync(new ListFormsRequest
            {
                Page = request.Page,
                PageSize = AssistantActionLimits.ChoicesPerPage,
                Search = request.Search,
            }, ct);
            return page.Map(form => new AssistantActionChoiceRow(form.Id.ToString("D"), form.Name));
        }

        return AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode);
    }

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(
        AssistantActionDefinition action, string target, CancellationToken ct) =>
        Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));

    public Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft.Action.Id switch
        {
            CreateId => ResolveCreateAsync(draft, ct),
            EditId or MoveId or RemoveId or FolderFormsId => ResolveFolderTargetAsync(draft, ct),
            FormFoldersId => ResolveFormFoldersAsync(draft, ct),
            CatalogFoldersId => ResolveCatalogFoldersAsync(draft, ct),
            _ => Task.FromResult(Result.Failure<AssistantActionResolution>(ContractErrors.NotImplemented)),
        };
    }

    public Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        return resolution.Action.Id switch
        {
            CreateId => ReviewCreateAsync(resolution, ct),
            EditId or MoveId or RemoveId or FolderFormsId => ReviewFolderTargetAsync(resolution, ct),
            FormFoldersId => ReviewFormFoldersAsync(resolution, ct),
            CatalogFoldersId => ReviewCatalogFoldersAsync(resolution, ct),
            _ => Task.FromResult(Result.Failure<AssistantActionReview>(ContractErrors.NotImplemented)),
        };
    }

    Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(
        AssistantActionResolution resolution, uint? expectedVersion, bool writing, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        return resolution.Action.Id switch
        {
            CreateId => PrepareCreateAsync(resolution, ct),
            EditId => PrepareEditAsync(resolution, expectedVersion, ct),
            MoveId => PrepareMoveAsync(resolution, expectedVersion, writing, ct),
            RemoveId => PrepareRemoveAsync(resolution, expectedVersion, ct),
            FolderFormsId => PrepareFolderFormsAsync(resolution, expectedVersion, ct),
            FormFoldersId => PrepareElementFoldersAsync(resolution, expectedVersion, isCatalog: false, ct),
            CatalogFoldersId => PrepareElementFoldersAsync(resolution, expectedVersion, isCatalog: true, ct),
            _ => Task.FromResult(Result.Failure<AssistantActionSaveRequest>(ContractErrors.NotImplemented)),
        };
    }

    private async Task<Result<AssistantActionResolution>> ResolveCreateAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        var byId = await ListFoldersAsync(ct);
        var values = new List<AssistantActionResolvedValue>();
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var input in draft.Values)
            ResolveScalarOrParent(input, byId, draft.RequireExactReferences, values, errors);

        RequireField(NameField, values, errors);
        return AssistantActionInputs.Close(draft, WithReferences(new(draft.Action, null, null, values), byId), errors);
    }

    private async Task<Result<AssistantActionResolution>> ResolveFolderTargetAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        var byId = await ListFoldersAsync(ct);
        var target = FindFolderTarget(draft, byId);
        if (target.IsFailure) return OnTarget(draft, target.Error);

        var folder = target.Value;
        if (draft.Action.Id is MoveId or RemoveId && folder.SystemKey is not null)
            return OnTarget(draft, FormFolderErrors.SystemProtected);
        if (draft.Action.Id == RemoveId && draft.Values.Count > 0)
            return AssistantActionInputs.Invalid(draft.Values[0].Field, ValidationError.ErrorCode);

        var references = new List<AssistantActionReference>();
        var values = new List<AssistantActionResolvedValue>();
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var input in draft.Values)
        {
            if (draft.Action.Id == FolderFormsId && input.Field == FormsField)
                await ResolveFormsOpsAsync(input, draft.RequireExactReferences, values, references, errors, ct);
            else
                ResolveScalarOrParent(input, byId, draft.RequireExactReferences, values, errors);
        }

        // Olvidarse del destino no es mover al primer nivel: ese se pide con el campo vacío.
        if (draft.Action.Id == MoveId) RequireField(ParentFolderField, values, errors);
        if (draft.Action.Id == FolderFormsId) RequireField(FormsField, values, errors);
        return AssistantActionInputs.Close(draft,
            WithReferences(new(draft.Action, folder.Id, folder.Version, values), byId, references), errors);
    }

    private async Task<Result<AssistantActionResolution>> ResolveFormFoldersAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        var form = await FindFormTargetAsync(draft, ct);
        if (form.IsFailure) return OnTarget(draft, form.Error);

        var currentIds = await folders.ListFolderIdsForFormAsync(form.Value.Id, ct) ?? [];
        var byId = await ListFoldersAsync(ct);
        var (values, errors) = ResolveFoldersOps(draft, byId);
        return AssistantActionInputs.Close(draft,
            WithReferences(new(draft.Action, form.Value.Id, FormFolderMembershipRevision.ToVersion(currentIds), values), byId,
                [new("form", form.Value.Id, form.Value.Version)]), errors);
    }

    private async Task<Result<AssistantActionResolution>> ResolveCatalogFoldersAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        var catalog = await FindCatalogTargetAsync(draft, ct);
        if (catalog.IsFailure) return OnTarget(draft, catalog.Error);

        var currentIds = await folders.ListFolderIdsForCatalogAsync(catalog.Value.Id, ct) ?? [];
        var byId = await ListFoldersAsync(ct);
        var (values, errors) = ResolveFoldersOps(draft, byId);
        return AssistantActionInputs.Close(draft,
            WithReferences(new(draft.Action, catalog.Value.Id, FormFolderMembershipRevision.ToVersion(currentIds), values), byId,
                [new("catalog", catalog.Value.Id, catalog.Value.Version)]), errors);
    }

    private async Task<Dictionary<Guid, FormFolderMetaRow>> ListFoldersAsync(CancellationToken ct) =>
        (await folders.ListAllMetaAsync(ct)).ToDictionary(folder => folder.Id);

    // Por MCP el error del destino es el mismo que el de la ruta HTTP; en el chat vuelve con su campo, para que el modelo pregunte.
    private static Error OnTarget(AssistantActionDraft draft, Error error) =>
        draft.RequireExactReferences ? error : AssistantActionInputs.Invalid(TargetField, error.Code);

    // Un campo que la acción necesita y no vino. Si vino mal, queda su propio error.
    private static void RequireField(string field, List<AssistantActionResolvedValue> values, Dictionary<string, string[]> errors)
    {
        if (!values.Any(value => value.Field == field)) errors.TryAdd(field, [ValidationError.ErrorCode]);
    }

    private static void ResolveScalarOrParent(
        AssistantActionInput input, Dictionary<Guid, FormFolderMetaRow> byId, bool exact,
        List<AssistantActionResolvedValue> values, Dictionary<string, string[]> errors)
    {
        if (input.Field == NameField)
        {
            if (input.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(input.Value.GetString()))
                errors[NameField] = [ValidationError.ErrorCode];
            else
                values.Add(new(NameField, input.Value, null, null));
            return;
        }

        if (input.Field == IconField)
        {
            if (input.Value.ValueKind == JsonValueKind.Null)
            {
                values.Add(new(IconField, input.Value, null, null));
                return;
            }
            var text = input.Value.ValueKind == JsonValueKind.String ? input.Value.GetString() : null;
            if (text is null || (text.Length > 0 && !FormIcon.IsValid(text)))
                errors[IconField] = [FormFolderErrors.IconInvalidCode];
            else
                values.Add(new(IconField, input.Value, null, null));
            return;
        }

        if (input.Field == ParentFolderField)
        {
            var raw = input.Value.ValueKind == JsonValueKind.String ? input.Value.GetString()?.Trim() : null;
            if (input.Value.ValueKind == JsonValueKind.Null || string.IsNullOrEmpty(raw))
            {
                values.Add(new(ParentFolderField, input.Value, null, null));
                return;
            }

            var resolved = ResolveFolderReference(raw, byId, exact, rootsOnly: true);
            if (resolved.IsFailure) errors[ParentFolderField] = [resolved.Error.Code];
            else values.Add(new(ParentFolderField, input.Value, JsonSerializer.SerializeToElement(resolved.Value.Folder.Id.ToString("D")), resolved.Value.Doubt));
            return;
        }

        errors[input.Field] = [ValidationError.ErrorCode];
    }

    private async Task ResolveFormsOpsAsync(
        AssistantActionInput input, bool exact, List<AssistantActionResolvedValue> values,
        List<AssistantActionReference> references, Dictionary<string, string[]> errors, CancellationToken ct)
    {
        var read = ReadOps(input, errors);
        var candidates = new List<(string Path, string Op, Guid Id, string? Name, string? Doubt)>();
        foreach (var (path, op, text) in read)
        {
            if (ReadId(text) is { } id)
            {
                candidates.Add((path, op, id, null, null));
                continue;
            }
            var found = await SearchFormAsync(text, exact, ct);
            if (found.IsFailure) errors[path] = [found.Error.Code];
            else candidates.Add((path, op, found.Value.Id, found.Value.Name, found.Value.Doubt));
        }

        // Un lote también para los elegidos por texto. Si el nombre cambió durante la búsqueda, no se sella otra elección.
        var rows = await forms.ListActionReferencesAsync([.. candidates.Select(item => item.Id)], ct);
        var ops = new List<AssistantActionOp<Guid>>();
        foreach (var item in candidates)
        {
            if (!rows.TryGetValue(item.Id, out var row) || (item.Name is not null && row.Name != item.Name))
                errors[item.Path] = [FormDefinitionErrors.NotFoundCode];
            else AddOp(ops, new(item.Op, item.Id, item.Doubt), item.Path, errors);
        }

        references.AddRange(ops.Select(op => new AssistantActionReference("form", op.Id, rows[op.Id].Version)));
        values.Add(ResolvedOps(input, ops));
    }

    private static (List<AssistantActionResolvedValue> Values, Dictionary<string, string[]> Errors) ResolveFoldersOps(
        AssistantActionDraft draft, Dictionary<Guid, FormFolderMetaRow> byId)
    {
        var values = new List<AssistantActionResolvedValue>();
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var input in draft.Values)
        {
            if (input.Field != FoldersField)
            {
                errors[input.Field] = [ValidationError.ErrorCode];
                continue;
            }

            var ops = new List<AssistantActionOp<Guid>>();
            foreach (var (path, op, text) in ReadOps(input, errors))
            {
                var found = ResolveFolderReference(text, byId, draft.RequireExactReferences, rootsOnly: false);
                if (found.IsFailure) errors[path] = [found.Error.Code];
                else AddOp(ops, new(op, found.Value.Folder.Id, found.Value.Doubt), path, errors);
            }

            values.Add(ResolvedOps(input, ops));
        }

        RequireField(FoldersField, values, errors);
        return (values, errors);
    }

    private static List<(string Path, string Op, string Text)> ReadOps(AssistantActionInput input, Dictionary<string, string[]> errors)
    {
        var read = new List<(string Path, string Op, string Text)>();
        if (input.Value.ValueKind != JsonValueKind.Array || input.Value.GetArrayLength() == 0)
        {
            errors[input.Field] = [ValidationError.ErrorCode];
            return read;
        }

        var index = 0;
        foreach (var item in input.Value.EnumerateArray())
        {
            var path = $"{input.Field}.{index++}";
            if (AssistantActionInputs.TryReadOp(item, out var op, out var text)) read.Add((path, op, text));
            else errors[path] = [ValidationError.ErrorCode];
        }

        return read;
    }

    // Agregar y quitar lo mismo en un pedido se contradice: vuelve con su lugar en la lista. Repetir la misma operación no suma otra.
    private static void AddOp(List<AssistantActionOp<Guid>> ops, AssistantActionOp<Guid> added, string path, Dictionary<string, string[]> errors)
    {
        if (ops.Find(item => item.Id == added.Id) is not { } previous) ops.Add(added);
        else if (previous.Op != added.Op) errors[path] = [ValidationError.ErrorCode];
    }

    private static AssistantActionResolvedValue ResolvedOps(AssistantActionInput input, List<AssistantActionOp<Guid>> ops) =>
        new(input.Field, input.Value, JsonSerializer.SerializeToElement(ops, AssistantActionInputs.Json),
            ops.Any(item => item.Doubt is not null) ? AssistantActionDoubts.Similar : null);

    private static AssistantActionResolution WithReferences(AssistantActionResolution resolution, Dictionary<Guid, FormFolderMetaRow> byId,
        IReadOnlyList<AssistantActionReference>? elements = null)
    {
        var ids = new HashSet<Guid>();
        if (AssistantActionInputs.IdOf(AssistantActionInputs.ResolvedOf(resolution, ParentFolderField)) is { } parent) ids.Add(parent);
        // La versión de pertenencia no detecta un cambio de nombre. La etiqueta de una subcarpeta incluye también al padre.
        if (resolution.Action.Id is FormFoldersId or CatalogFoldersId)
        {
            foreach (var op in AssistantActionInputs.OpsOf<Guid>(resolution, FoldersField))
            {
                ids.Add(op.Id);
                if (byId.GetValueOrDefault(op.Id)?.ParentFolderId is { } root) ids.Add(root);
            }
        }
        else if (resolution.TargetId is { } target && byId.GetValueOrDefault(target)?.ParentFolderId is { } previous)
            ids.Add(previous);
        return resolution with
        {
            References = [.. ids.Where(byId.ContainsKey).Select(id => new AssistantActionReference("folder", id, byId[id].Version)),
                .. (elements ?? [])],
        };
    }

    private async Task<Result<AssistantActionReview>> ReviewCreateAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        var byId = await ListFoldersAsync(ct);
        var views = BuildFolderViews(resolution, byId);
        if (views.IsFailure) return views.Error;
        return new AssistantActionReview(null, views.Value) { References = WithReferences(resolution, byId).References };
    }

    private async Task<Result<AssistantActionReview>> ReviewFolderTargetAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        if (resolution.TargetId is not { } targetId) return FormFolderErrors.NotFound;
        var byId = await ListFoldersAsync(ct);
        if (!byId.TryGetValue(targetId, out var folder)) return FormFolderErrors.NotFound;

        var target = new AssistantActionTargetView(folder.Id, FolderLabel(folder, byId), folder.Version);
        if (resolution.Action.Id == RemoveId)
            return await folders.FindDetailCountsAsync(folder.Id, ct) is { } counts
                ? new AssistantActionReview(target with { Detail = RemovalDetail(counts) }, [])
                { References = WithReferences(resolution, byId).References }
                : FormFolderErrors.NotFound;

        var references = new List<AssistantActionReference>();
        var views = resolution.Action.Id == FolderFormsId
            ? await BuildFormViewsAsync(resolution, references, ct)
            : BuildFolderViews(resolution, byId);
        if (views.IsFailure) return views.Error;
        var previous = folder.ParentFolderId is { } parent ? byId.GetValueOrDefault(parent)?.Name : FormsTexts.Get(TopLevelText);
        return new AssistantActionReview(target, [.. views.Value.Select(view => view with
        {
            Before = view.Field switch
            {
                NameField => folder.Name,
                IconField => folder.Icon,
                ParentFolderField => previous,
                _ => view.Before,
            },
        })])
        {
            References = WithReferences(resolution, byId, references).References,
            Current = resolution.Action.Id switch
            {
                EditId => [Now(NameField, folder.Name), Now(IconField, folder.Icon)],
                MoveId => [Now(ParentFolderField, folder.ParentFolderId?.ToString("D"), previous), Now(IconField, folder.Icon)],
                _ => [],
            },
        };

        static AssistantActionValueView Now(string field, string? value, string? label = null) =>
            new(field, JsonSerializer.SerializeToElement(value), label, null);
    }

    private async Task<Result<IReadOnlyList<AssistantActionValueView>>> BuildFormViewsAsync(AssistantActionResolution resolution,
        List<AssistantActionReference> references, CancellationToken ct)
    {
        var ops = AssistantActionInputs.OpsOf<Guid>(resolution, FormsField);
        var rows = await forms.ListActionReferencesAsync([.. ops.Select(op => op.Id)], ct);
        if (ops.Any(op => !rows.ContainsKey(op.Id))) return FormDefinitionErrors.NotFound;
        references.AddRange(ops.Select(op => new AssistantActionReference("form", op.Id, rows[op.Id].Version)));
        if (ops.Length > AssistantActionLimits.MaxChatRows)
            return ops.Select(op => OpView(FormsField, op, rows[op.Id].Name)).ToArray();
        var badges = await folders.ListFormBadgesAsync([.. rows.Keys], FormFolderLimits.MaxFoldersPerOrganization, ct);
        return ops.Select(op => OpView(FormsField, op, rows[op.Id].Name) with
        {
            // El formulario existe (arriba): sin fila es que no está en ninguna carpeta, y con más de las que se leyeron no se sabe.
            Before = !badges.TryGetValue(op.Id, out var row) ? Assignment(false)
                : row.TotalCount == row.Badges.Count ? Assignment(row.Badges.Any(item => item.Id == resolution.TargetId)) : null,
        }).ToArray();
    }

    // Lo que se va con la carpeta y lo que queda, con los recuentos del momento: es lo que la persona lee antes de confirmar.
    private static string RemovalDetail(FormFolderCountsRow counts)
    {
        return Format("Detail", Quantity("Subfolders", counts.SubfolderCount), Quantity("Forms", counts.FormCount),
            Quantity("Catalogs", counts.CatalogCount));

        static string Quantity(string what, int count) => Format(what + (count == 1 ? ".Singular" : ".Plural"), count);
        static string Format(string key, params object[] args) =>
            DisplayFormatter.FormatResource(FormsTexts.Get(RemovalText + key), CultureInfo.CurrentCulture, args);
    }

    private async Task<Result<AssistantActionReview>> ReviewFormFoldersAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        if (resolution.TargetId is not { } targetId) return FormDefinitionErrors.NotFound;
        var form = await forms.FindAsync(targetId, ct);
        if (form is null) return FormDefinitionErrors.NotFound;
        var currentIds = await folders.ListFolderIdsForFormAsync(form.Id, ct) ?? [];
        return await BuildElementFoldersReviewAsync(new("form", form.Id, form.Version), form.Name, currentIds, resolution, ct);
    }

    private async Task<Result<AssistantActionReview>> ReviewCatalogFoldersAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        if (resolution.TargetId is not { } targetId) return FormCatalogErrors.NotFound;
        var catalog = await catalogs.FindAsync(targetId, ct);
        if (catalog is null) return FormCatalogErrors.NotFound;
        var currentIds = await folders.ListFolderIdsForCatalogAsync(catalog.Id, ct) ?? [];
        return await BuildElementFoldersReviewAsync(new("catalog", catalog.Id, catalog.Version), catalog.Name, currentIds, resolution, ct);
    }

    private async Task<Result<AssistantActionReview>> BuildElementFoldersReviewAsync(
        AssistantActionReference target, string targetName, IReadOnlyList<Guid> currentIds, AssistantActionResolution resolution, CancellationToken ct)
    {
        var byId = await ListFoldersAsync(ct);
        var ops = AssistantActionInputs.OpsOf<Guid>(resolution, FoldersField);
        var views = new List<AssistantActionValueView>();
        foreach (var op in ops)
        {
            if (!byId.TryGetValue(op.Id, out var folder)) return FormFolderErrors.NotFound;
            views.Add(OpView(FoldersField, op, FolderLabel(folder, byId)) with { Before = Assignment(currentIds.Contains(op.Id)) });
        }

        return new AssistantActionReview(new(target.Id, targetName, FormFolderMembershipRevision.ToVersion(currentIds)), views)
        {
            References = WithReferences(resolution, byId, [target]).References,
            Current = [.. currentIds.Where(byId.ContainsKey)
                .Select(id => AssistantActionInputs.Chosen(FoldersField, id.ToString("D"), FolderLabel(byId[id], byId)))],
        };
    }

    private static string Assignment(bool assigned) => FormsTexts.Get(assigned ? "Folder.Assigned" : "Folder.Unassigned");

    private static AssistantActionValueView OpView(string field, AssistantActionOp<Guid> op, string label) =>
        new(field, JsonSerializer.SerializeToElement(new { op = op.Op, id = op.Id.ToString("D") }), label, op.Doubt);

    private static Result<IReadOnlyList<AssistantActionValueView>> BuildFolderViews(
        AssistantActionResolution resolution, Dictionary<Guid, FormFolderMetaRow> byId)
    {
        var views = new List<AssistantActionValueView>();
        foreach (var value in resolution.Values)
        {
            if (value.Field != ParentFolderField)
                views.Add(new(value.Field, value.Written, null, value.Doubt));
            else if (AssistantActionInputs.IdOf(value.Resolved) is not { } parentId)
                views.Add(new(ParentFolderField, NoParent, FormsTexts.Get(TopLevelText), value.Doubt));
            else if (byId.TryGetValue(parentId, out var parent))
                views.Add(new(ParentFolderField, value.Resolved!.Value, parent.Name, value.Doubt));
            else return FormFolderErrors.NotFound;
        }

        return views;
    }

    private async Task<Result<AssistantActionSaveRequest>> PrepareCreateAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        var name = ReadText(resolution, NameField);
        var parentId = AssistantActionInputs.IdOf(AssistantActionInputs.ResolvedOf(resolution, ParentFolderField));
        var icon = ReadIcon(resolution).Icon;
        var request = new CreateFormFolderRequest(name, parentId, icon, null);
        if (await RequestValidator.ValidateAsync(request, createValidators, ct) is { } failure)
            return AssistantActionInputs.OnActionFields(failure, JsonNamingPolicy.CamelCase.ConvertName);
        return new AssistantActionSaveRequest(request);
    }

    private async Task<Result<AssistantActionSaveRequest>> PrepareEditAsync(
        AssistantActionResolution resolution, uint? expectedVersion, CancellationToken ct)
    {
        if (resolution.TargetId is not { } targetId) return FormFolderErrors.NotFound;
        var all = await folders.ListAllMetaAsync(ct);
        var current = all.SingleOrDefault(folder => folder.Id == targetId);
        if (current is null) return FormFolderErrors.NotFound;

        var name = ReadText(resolution, NameField) ?? current.Name;
        var (replaceIcon, icon) = ReadIcon(resolution);
        var request = new UpdateFormFolderRequest(targetId, name, icon, replaceIcon, expectedVersion ?? current.Version);
        if (await RequestValidator.ValidateAsync(request, updateValidators, ct) is { } failure)
            return AssistantActionInputs.OnActionFields(failure, JsonNamingPolicy.CamelCase.ConvertName);
        return new AssistantActionSaveRequest(request);
    }

    private async Task<Result<AssistantActionSaveRequest>> PrepareMoveAsync(
        AssistantActionResolution resolution, uint? expectedVersion, bool writing, CancellationToken ct)
    {
        if (resolution.TargetId is not { } targetId) return FormFolderErrors.NotFound;
        var all = await folders.ListAllMetaAsync(ct);
        var current = all.SingleOrDefault(folder => folder.Id == targetId);
        if (current is null) return FormFolderErrors.NotFound;
        if (current.SystemKey is not null) return FormFolderErrors.SystemProtected;

        var parentId = AssistantActionInputs.IdOf(AssistantActionInputs.ResolvedOf(resolution, ParentFolderField));
        // Un movimiento que la ruta va a rechazar vuelve antes de proponerlo: la persona no confirma algo imposible.
        var impossible = parentId == targetId ? FormFolderErrors.CannotMoveIntoSelf
            : parentId is not null && all.Any(folder => folder.ParentFolderId == targetId) ? FormFolderErrors.HasSubfolders
            : null;
        if (impossible is not null) return writing ? impossible : AssistantActionInputs.Invalid(ParentFolderField, impossible.Code);

        var (replaceIcon, icon) = ReadIcon(resolution);
        var request = new MoveFormFolderRequest(targetId, parentId, icon, replaceIcon, expectedVersion ?? current.Version);
        if (await RequestValidator.ValidateAsync(request, moveValidators, ct) is { } failure)
            return AssistantActionInputs.OnActionFields(failure, JsonNamingPolicy.CamelCase.ConvertName);
        return new AssistantActionSaveRequest(request);
    }

    private async Task<Result<AssistantActionSaveRequest>> PrepareRemoveAsync(
        AssistantActionResolution resolution, uint? expectedVersion, CancellationToken ct)
    {
        if (resolution.TargetId is not { } targetId) return FormFolderErrors.NotFound;
        var all = await folders.ListAllMetaAsync(ct);
        var current = all.SingleOrDefault(folder => folder.Id == targetId);
        if (current is null) return FormFolderErrors.NotFound;
        if (current.SystemKey is not null) return FormFolderErrors.SystemProtected;

        return new AssistantActionSaveRequest(new DeleteFormFolderRequest(targetId, expectedVersion ?? current.Version));
    }

    private async Task<Result<AssistantActionSaveRequest>> PrepareFolderFormsAsync(
        AssistantActionResolution resolution, uint? expectedVersion, CancellationToken ct)
    {
        if (resolution.TargetId is not { } targetId) return FormFolderErrors.NotFound;
        var all = await folders.ListAllMetaAsync(ct);
        var current = all.SingleOrDefault(folder => folder.Id == targetId);
        if (current is null) return FormFolderErrors.NotFound;

        var ops = AssistantActionInputs.OpsOf<Guid>(resolution, FormsField);
        Guid[] addIds = [.. ops.Where(op => op.Op == AssistantActionInputs.Add).Select(op => op.Id)];
        Guid[] removeIds = [.. ops.Where(op => op.Op == AssistantActionInputs.Remove).Select(op => op.Id)];
        var request = new UpdateFormFolderFormsRequest(targetId, expectedVersion ?? current.Version, addIds, removeIds);
        if (await RequestValidator.ValidateAsync(request, folderFormsValidators, ct) is { } failure)
            return AssistantActionInputs.OnActionFields(failure, JsonNamingPolicy.CamelCase.ConvertName);
        return new AssistantActionSaveRequest(request);
    }

    private async Task<Result<AssistantActionSaveRequest>> PrepareElementFoldersAsync(
        AssistantActionResolution resolution, uint? expectedVersion, bool isCatalog, CancellationToken ct)
    {
        if (resolution.TargetId is not { } targetId) return isCatalog ? FormCatalogErrors.NotFound : FormDefinitionErrors.NotFound;
        var currentIds = isCatalog
            ? await folders.ListFolderIdsForCatalogAsync(targetId, ct)
            : await folders.ListFolderIdsForFormAsync(targetId, ct);
        if (currentIds is null) return isCatalog ? FormCatalogErrors.NotFound : FormDefinitionErrors.NotFound;
        if (expectedVersion is { } version && FormFolderMembershipRevision.ToVersion(currentIds) != version)
            return RequestErrors.ConcurrencyConflict;

        var ops = AssistantActionInputs.OpsOf<Guid>(resolution, FoldersField);
        var updatedIds = AssistantActionInputs.Apply(currentIds, ops).Order().ToArray();
        var revision = FormFolderMembershipRevision.Compute(currentIds);
        var request = new UpdateAssignedFoldersRequest(targetId, revision, updatedIds) { IsCatalog = isCatalog };
        if (await RequestValidator.ValidateAsync(request, assignedFoldersValidators, ct) is { } failure)
            return AssistantActionInputs.OnActionFields(failure, JsonNamingPolicy.CamelCase.ConvertName);
        return new AssistantActionSaveRequest(request);
    }

    private static Result<FormFolderMetaRow> FindFolderTarget(AssistantActionDraft draft, Dictionary<Guid, FormFolderMetaRow> byId)
    {
        if (TargetIdOf(draft) is { } id) return byId.TryGetValue(id, out var exact) ? exact : FormFolderErrors.NotFound;
        return ChooseTarget(byId.Values.ToArray(), folder => FolderNames(folder, byId), draft.Target,
            FormFolderErrors.NotFound, FormFolderErrors.Ambiguous);
    }

    private async Task<Result<FormStoredDetailRow>> FindFormTargetAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (TargetIdOf(draft) is not { } id)
        {
            var chosen = ChooseTarget(await ListSimilarFormsAsync(draft.Target, ct), row => [row.Name], draft.Target,
                FormDefinitionErrors.NotFound, FormDefinitionErrors.Ambiguous);
            if (chosen.IsFailure) return chosen.Error;
            id = chosen.Value.Id;
        }

        return await forms.FindAsync(id, ct) is { } stored ? stored : FormDefinitionErrors.NotFound;
    }

    private async Task<Result<FormCatalogStoredRow>> FindCatalogTargetAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (TargetIdOf(draft) is not { } id)
        {
            if (!AssistantActionInputs.IsWritten(draft.Target)) return FormCatalogErrors.NotFound;
            var page = await catalogs.ListAsync(new ListFormCatalogsRequest
            {
                Page = 1,
                PageSize = AssistantActionLimits.Candidates,
                Search = AssistantActionInputs.SearchOf(draft.Target),
            }, contactsChannelAvailable: true, ct);
            var chosen = ChooseTarget(page.Items, row => [row.Name], draft.Target, FormCatalogErrors.NotFound, FormCatalogErrors.Ambiguous);
            if (chosen.IsFailure) return chosen.Error;
            id = chosen.Value.Id;
        }

        return await catalogs.FindAsync(id, ct) is { } stored ? stored : FormCatalogErrors.NotFound;
    }

    // MCP manda el identificador aparte. En el chat, el modelo puede escribir el que leyó en un listado.
    private static Guid? TargetIdOf(AssistantActionDraft draft) => draft.TargetId ?? ReadId(draft.Target);

    private static Guid? ReadId(string? text) => Guid.TryParseExact(text?.Trim(), "D", out var id) && id != Guid.Empty ? id : null;

    // Un solo nombre igual o, si no hay ninguno igual, un solo parecido. Entre varios no se elige: el modelo pregunta cuál.
    private static Result<T> ChooseTarget<T>(IReadOnlyList<T> candidates, Func<T, IEnumerable<string>> names, string? text,
        Error notFound, Error ambiguous)
    {
        if (!AssistantActionInputs.IsWritten(text)) return notFound;
        var chosen = candidates.Where(item => names(item).Any(name => AssistantActionInputs.Same(name, text))).ToArray();
        if (chosen.Length == 0) chosen = [.. candidates.Where(item => names(item).Any(name => AssistantActionInputs.Contains(name, text)))];
        if (chosen.Length == 1) return chosen[0];
        return chosen.Length == 0 ? notFound : ambiguous;
    }

    private async Task<IReadOnlyList<FormSummaryResponse>> ListSimilarFormsAsync(string? text, CancellationToken ct) =>
        !AssistantActionInputs.IsWritten(text) ? [] : (await forms.ListAsync(new ListFormsRequest
        {
            Page = 1,
            PageSize = AssistantActionLimits.Candidates,
            Search = AssistantActionInputs.SearchOf(text),
        }, ct)).Items;

    private async Task<Result<(Guid Id, string Name, string? Doubt)>> SearchFormAsync(string text, bool exact, CancellationToken ct)
    {
        var similar = await ListSimilarFormsAsync(text, ct);
        var matched = AssistantActionInputs.Match(similar, row => [row.Name], text, exact);
        return matched is null
            ? (similar.Count > 1 ? FormDefinitionErrors.Ambiguous : FormDefinitionErrors.NotFound)
            : (matched.Value.Item.Id, matched.Value.Item.Name, matched.Value.Doubt);
    }

    private static Result<(FormFolderMetaRow Folder, string? Doubt)> ResolveFolderReference(
        string text, Dictionary<Guid, FormFolderMetaRow> byId, bool exact, bool rootsOnly)
    {
        if (ReadId(text) is { } id)
        {
            if (!byId.TryGetValue(id, out var byGuid)) return FormFolderErrors.NotFound;
            return rootsOnly && byGuid.ParentFolderId is not null ? FormFolderErrors.MaxDepthExceeded : (byGuid, null);
        }

        FormFolderMetaRow[] candidates = [.. byId.Values.Where(folder => !rootsOnly || folder.ParentFolderId is null)];
        var matched = AssistantActionInputs.Match(candidates, folder => FolderNames(folder, byId), text, exact);
        if (matched is not null) return (matched.Value.Item, matched.Value.Doubt);

        // La carpeta existe pero es una subcarpeta: lo que no se puede es el nivel, no la carpeta.
        if (rootsOnly && byId.Values.Any(folder => FolderNames(folder, byId).Any(name => AssistantActionInputs.Same(name, text))))
            return FormFolderErrors.MaxDepthExceeded;
        var similarCount = candidates.Count(folder => FolderNames(folder, byId).Any(name => AssistantActionInputs.Contains(name, text)));
        return similarCount > 1 ? FormFolderErrors.Ambiguous : FormFolderErrors.NotFound;
    }

    private static IEnumerable<string> FolderNames(FormFolderMetaRow folder, Dictionary<Guid, FormFolderMetaRow> byId) =>
        folder.ParentFolderId is { } parentId && byId.TryGetValue(parentId, out var parent)
            ? [$"{parent.Name} / {folder.Name}", folder.Name]
            : [folder.Name];

    private static string FolderLabel(FormFolderMetaRow folder, Dictionary<Guid, FormFolderMetaRow> byId) =>
        folder.ParentFolderId is { } parentId && byId.TryGetValue(parentId, out var parent)
            ? $"{parent.Name} / {folder.Name}"
            : folder.Name;

    private static string? ReadText(AssistantActionResolution resolution, string field) =>
        resolution.Values.SingleOrDefault(v => v.Field == field)?.Written is { ValueKind: JsonValueKind.String } element
            ? element.GetString()?.Trim()
            : null;

    private static (bool ReplaceIcon, string? Icon) ReadIcon(AssistantActionResolution resolution)
    {
        var entry = resolution.Values.SingleOrDefault(v => v.Field == IconField);
        if (entry is null) return (false, null);
        if (entry.Written.ValueKind == JsonValueKind.Null) return (true, null);
        var text = entry.Written.ValueKind == JsonValueKind.String ? entry.Written.GetString()?.Trim() : null;
        return (true, string.IsNullOrEmpty(text) ? null : text);
    }
}
