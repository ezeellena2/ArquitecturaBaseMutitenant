using System.Globalization;
using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Prepara la confirmación de anular una respuesta vigente sin leer sus valores ni escribir la respuesta.</summary>
internal sealed class FormRecordActionSource(IFormReader forms, IFormRecordActionReader records, DelegationPermissionsResolver permissions)
    : IAssistantActionSource
{
    private const string FormField = "formId";
    private const string ReasonField = "reason";
    private const string TargetPath = "target";
    private const string RecordRoute = "api/organization/forms/{id}/records/{recordId}";

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;
    public ResourceManager Texts => FormsTexts.ResourceManager;

    public static IReadOnlyList<AssistantActionDefinition> Actions { get; } =
    [
        new()
        {
            Id = "formrecords.void",
            Version = 1,
            Kind = AssistantActionKind.Other,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.RecordsCorrect),
            Module = "forms",
            SaveRoute = "POST " + RecordRoute + "/void",
            Target = new("GET " + RecordRoute),
            Confirmation = AssistantActionConfirmation.RemoveConfirmation,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp,
                "Anular una respuesta conserva a la persona que decide en la app."),
            Screen = "business.forms.records.detail",
            Fields =
            [
                new() { Name = FormField, Type = AssistantActionFieldType.Choice, Required = true },
                new() { Name = ReasonField, Type = AssistantActionFieldType.LongText, Required = true, MaxLength = TextLimits.Description },
            ],
        },
    ];

    public async Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request, CancellationToken ct)
    {
        if (request.Field != FormField) return AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode);
        if (!await CanReadRecordsAsync(ct)) return FormRecordErrors.NotAllowed;
        // Se anula también en un formulario dado de baja (93), como acepta FindFormAsync: primero los activos y, en las páginas
        // que siguen, los dados de baja. El total cuenta la última página de activos entera, así la siguiente no se saltea.
        var size = AssistantActionLimits.ChoicesPerPage;
        var page = Math.Max(PagedRequest.DefaultPage, request.Page);
        var search = new ListFormsRequest
        {
            Search = AssistantActionInputs.IsWritten(request.Search) ? AssistantActionInputs.SearchOf(request.Search) : null,
            PageSize = size,
        };
        var active = await forms.ListAsync(search with { Page = page, Status = FormStatusFilter.All }, ct);
        var activePages = (active.TotalCount + size - 1) / size;
        var deactivated = await forms.ListAsync(search with
        {
            Page = Math.Max(PagedRequest.DefaultPage, page - activePages),
            Status = FormStatusFilter.Deactivated,
        }, ct);
        var items = page <= activePages ? active.Items : deactivated.Items;
        return new PagedResult<AssistantActionChoiceRow>([.. items.Select(form => new AssistantActionChoiceRow(form.Id.ToString("D"), form.Name))],
            page, size, activePages * size + deactivated.TotalCount);
    }

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (!await CanReadRecordsAsync(ct)) return FormRecordErrors.NotAllowed;
        var formInput = FindInput(draft.Values, FormField);
        if (!AssistantActionInputs.IsWritten(formInput)) return AssistantActionInputs.Invalid(FormField, FormDefinitionErrors.NotFoundCode);
        var formResult = await FindFormAsync(formInput, ct);
        if (formResult.IsFailure) return AssistantActionInputs.Invalid(FormField, formResult.Error.Code);
        var form = formResult.Value;
        if (!TryRecordNumber(form.Prefix, draft.Target, out var number)
            || await records.FindCurrentByNumberAsync(form.Id, number, ct) is not { } record)
            return AssistantActionInputs.Invalid(TargetPath, FormRecordErrors.NotFound.Code);
        if (FormRecordMutationPolicy.CheckState(record.State, own: false) is { } unavailable)
            return AssistantActionInputs.Invalid(TargetPath, unavailable.Code);
        var reasonInput = FindInput(draft.Values, ReasonField);
        var reason = FormRecordMutationPolicy.ValidateReason(reasonInput);
        if (reason.IsFailure) return reason.Error;
        return new AssistantActionResolution(draft.Action, record.Id, record.Version,
        [
            new(FormField, JsonSerializer.SerializeToElement(formInput), JsonSerializer.SerializeToElement(form.Id), null),
            new(ReasonField, JsonSerializer.SerializeToElement(reasonInput), JsonSerializer.SerializeToElement(reason.Value), null),
        ])
        { SubjectUserIds = record.RespondentUserId is { } subject ? [subject] : [] };
    }

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken ct) => Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        if (!await CanReadRecordsAsync(ct)) return FormRecordErrors.NotAllowed;
        var formValue = AssistantActionInputs.ResolvedOf(resolution, FormField);
        if (AssistantActionInputs.IdOf(formValue) is not { } formId
            || await forms.FindAsync(formId, ct) is not { } form
            || resolution.TargetId is not { } recordId
            || await records.FindByIdAsync(formId, recordId, ct) is not { } record
            || FormRecordMutationPolicy.CheckState(record.State, own: false) is not null)
            return FormRecordErrors.NotFound;

        var reason = FormRecordMutationPolicy.ValidateReason(ReadString(AssistantActionInputs.ResolvedOf(resolution, ReasonField)));
        if (reason.IsFailure) return reason.Error;
        return new AssistantActionReview(new(record.Id, FormRecord.FormatDisplayNumber(form.Prefix, record.Number), record.Version),
        [
            new(FormField, formValue!.Value, form.Name, null),
            new(ReasonField, JsonSerializer.SerializeToElement(reason.Value), null, null),
        ]);
    }

    public async Task<Result> ValidateAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        var reviewed = await ReviewAsync(resolution, ct);
        return reviewed.IsFailure ? reviewed.Error : Result.Success();
    }

    private async Task<bool> CanReadRecordsAsync(CancellationToken ct) =>
        (await permissions.ReadHeldAsync(ct)).Organization.Contains(Permissions.Forms.RecordsRead);

    private async Task<Result<FormSummaryResponse>> FindFormAsync(string name, CancellationToken ct)
    {
        var search = new ListFormsRequest { Search = AssistantActionInputs.SearchOf(name), PageSize = AssistantActionLimits.Candidates };
        var active = await forms.ListAsync(search with { Status = FormStatusFilter.All }, ct);
        var inactive = await forms.ListAsync(search with { Status = FormStatusFilter.Deactivated }, ct);
        var formsFound = active.Items.Concat(inactive.Items).ToArray();
        var exact = formsFound.Where(form => AssistantActionInputs.Same(form.Name, name)).ToArray();
        var candidates = exact.Length > 0 ? exact : formsFound.Where(form => AssistantActionInputs.Contains(form.Name, name)).ToArray();
        if (candidates.Length == 1) return candidates[0];
        return candidates.Length == 0 ? FormDefinitionErrors.NotFound : FormDefinitionErrors.Ambiguous;
    }

    private static bool TryRecordNumber(string prefix, string? target, out int number)
    {
        number = 0;
        if (!AssistantActionInputs.IsWritten(target)) return false;
        var text = target.Trim();
        var separator = text.LastIndexOf('-');
        return separator > 0 && AssistantActionInputs.Same(prefix, text[..separator])
            && int.TryParse(text.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0;
    }

    private static string? FindInput(IReadOnlyList<AssistantActionInput> values, string field) =>
        ReadString(values.FirstOrDefault(input => input.Field == field)?.Value);

    private static string? ReadString(JsonElement? value) => value is { ValueKind: JsonValueKind.String } input ? input.GetString() : null;
}
