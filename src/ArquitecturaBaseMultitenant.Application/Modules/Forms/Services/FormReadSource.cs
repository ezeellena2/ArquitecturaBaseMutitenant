using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Definiciones del mismo servicio que consulta el editor, bajo el acceso de Formularios.</summary>
internal sealed class FormReadSource(IFormDefinitionService definitions, IFormFolderReader folders) : IReadCapabilitySource
{
    internal const string List = "org_forms";
    internal const string Get = "org_form";
    internal const string Lifecycle = "org_form_lifecycle";

    public ResourceManager Texts => FormsTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        Define(List, [CapabilityParameter.Page, CapabilityParameter.PageSize, new("search", "string"),
            new("status", "string", Values: Enum.GetNames<FormStatusFilter>()),
            new("folderId", "uuid"), new("withoutFolder", "boolean")],
            ["GET api/organization/forms"], "business.forms"),
        Define(Get, [new("formId", "uuid", true)],
            ["GET api/organization/forms/{id}"], "business.forms.detail"),
        Define(Lifecycle, [new("formId", "uuid", true)],
            ["GET api/organization/forms/{id}/lifecycle"], "business.forms.detail"),
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        switch (capability.Key)
        {
            case List:
                return await ExecuteListAsync(arguments, ct);
            case Get:
                var form = await definitions.GetAsync(arguments.Id("formId")!.Value, ct);
                return form.IsFailure ? form.Error : CapabilityValue.Of(form.Value with { Icon = null, IconEditingEnabled = false }, new(new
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
                    Partial = false,
                }, []));
            case Lifecycle:
                var lifecycle = await definitions.GetLifecycleAsync(arguments.Id("formId")!.Value, ct);
                return lifecycle.IsFailure ? lifecycle.Error : CapabilityValue.Of(lifecycle.Value, new(new
                {
                    Lifecycle = lifecycle.Value,
                    Partial = false,
                }, []));
            default:
                throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a form definition capability.");
        }
    }

    private async Task<Result<CapabilityData>> ExecuteListAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var list = await definitions.ListAsync(new ListFormsRequest
        {
            Page = arguments.Page,
            PageSize = arguments.PageSize,
            Search = arguments.Text("search"),
            Status = arguments.EnumValue<FormStatusFilter>("status"),
            FolderId = arguments.Id("folderId"),
            WithoutFolder = arguments.Flag("withoutFolder") ?? false,
        }, ct);
        if (list.IsFailure) return list.Error;

        // Lo que pide asignar carpetas por MCP: sale de las carpetas del formulario y no de su diseño, así que no viene en la fila. Y todas
        // sus carpetas, que en la fila son las tres que muestra la pantalla.
        Guid[] ids = [.. list.Value.Items.Select(row => row.Id)];
        var versions = await folders.ListFormFolderVersionsAsync(ids, ct);
        var placed = await folders.ListFormBadgesAsync(ids, FormFolderLimits.MaxReadFolders, ct);
        return ProjectList(list.Value, versions, placed);
    }

    private static Result<CapabilityData> ProjectList(
        Common.Pagination.PagedResult<FormSummaryResponse> page,
        IReadOnlyDictionary<Guid, uint> versions,
        IReadOnlyDictionary<Guid, FormFolderBadgesRow> placed) =>
        CapabilityValue.Of(page.Map(row => new
        {
            row.Id,
            row.Name,
            row.Prefix,
            row.Audience,
            row.Status,
            row.QuestionCount,
            row.UpdatedAtUtc,
            row.ActiveVersionNumber,
            row.PublishedAtUtc,
            row.Publication,
            row.RecordCount,
            row.LastRecord,
            row.DeactivatedAtUtc,
            row.HasRecords,
            row.OpenSends,
            row.Retirement,
            row.CanLoad,
            row.AppOnly,
            row.WhatsAppConnected,
            row.Pending,
            Folders = placed.GetValueOrDefault(row.Id)?.Badges ?? [],
            row.FolderCount,
            FoldersVersion = versions[row.Id],
        }), new(new
        {
            Items = page.Items.Take(CapabilityLimits.PageRows).Select(row => new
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
                Folders = placed.GetValueOrDefault(row.Id)?.Badges ?? [],
                row.FolderCount,
            }).ToArray(),
            page.TotalCount,
            page.HasNext,
            Partial = false,
        }, []));

    private static ReadCapability Define(string key, IReadOnlyList<CapabilityParameter> parameters,
        IReadOnlyList<string> routes, string screen) =>
        new(key, 1, Access.Business, [Permissions.Forms.Read], "forms", parameters)
        {
            Exposure = CapabilityExposure.Organization,
            Routes = routes,
            Screen = screen,
        };
}
