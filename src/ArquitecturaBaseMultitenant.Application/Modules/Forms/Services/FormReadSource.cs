using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Definiciones del mismo servicio que consulta el editor, bajo el acceso de Formularios.</summary>
internal sealed class FormReadSource(IFormDefinitionService definitions) : IReadCapabilitySource
{
    internal const string List = "org_forms";
    internal const string Get = "org_form";
    internal const string Lifecycle = "org_form_lifecycle";

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        Define(List, [CapabilityParameter.Page, CapabilityParameter.PageSize, new("search", "string"),
            new("status", "string", Values: Enum.GetNames<FormStatusFilter>())]),
        Define(Get, [new("formId", "uuid", true)]),
        Define(Lifecycle, [new("formId", "uuid", true)]),
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        switch (capability.Key)
        {
            case List:
                var list = await definitions.ListAsync(new ListFormsRequest
                {
                    Page = arguments.Page,
                    PageSize = arguments.PageSize,
                    Search = arguments.Text("search"),
                    Status = arguments.EnumValue<FormStatusFilter>("status"),
                }, ct);
                return list.IsFailure ? list.Error : CapabilityValue.Of(list.Value, new(list.Value.Map(row => new
                {
                    row.Id,
                    row.Name,
                    row.Prefix,
                    row.Audience,
                    row.Status,
                    row.QuestionCount,
                    row.ActiveVersionNumber,
                    row.RecordCount,
                    row.DeactivatedAtUtc,
                    row.AppOnly,
                    LoadsInApp = row.CanLoad,
                }), []));
            case Get:
                var form = await definitions.GetAsync(arguments.Id("formId")!.Value, ct);
                return form.IsFailure ? form.Error : CapabilityValue.Of(form.Value, new(new
                {
                    form.Value.Id,
                    form.Value.Name,
                    form.Value.Prefix,
                    form.Value.Audience,
                    form.Value.AppOnly,
                    ActiveVersionAppOnly = form.Value.ActiveVersion?.AppOnly,
                    Questions = form.Value.Questions.Select(question => new
                    {
                        question.FieldId,
                        question.Type,
                        question.Label,
                        question.Required,
                        question.VisibleIf,
                        question.Calculation,
                        question.Rows,
                        question.RowsOf,
                    }).ToArray(),
                    DeactivatedAtUtc = form.Value.Deactivated?.AtUtc,
                }, []));
            case Lifecycle:
                var lifecycle = await definitions.GetLifecycleAsync(arguments.Id("formId")!.Value, ct);
                return lifecycle.IsFailure ? lifecycle.Error : CapabilityValue.Of(lifecycle.Value, new(lifecycle.Value, []));
            default:
                throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a form definition capability.");
        }
    }

    private static ReadCapability Define(string key, IReadOnlyList<CapabilityParameter> parameters) =>
        new(key, 1, Access.Business, [Permissions.Forms.Read], "forms", parameters);
}
