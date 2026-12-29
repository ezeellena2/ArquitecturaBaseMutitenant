using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Configuración, opciones de catálogo y estado de documentos de la organización activa.</summary>
internal sealed class FormManagementReadSource(ITenantContext tenant, IFormSettingsService settings, IFormCatalogService catalogs,
    IFormDocumentQueryService documents) : IReadCapabilitySource
{
    private const string Settings = "org_form_settings";
    internal const string Catalog = "org_form_catalog";
    internal const string Documents = "org_form_documents";

    public ResourceManager Texts => FormsTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Settings, 1, Access.Business, [Permissions.Forms.Read], "forms", [])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/forms/settings"],
            Screen = "business.forms.settings",
        },
        new(Catalog, 1, Access.Business, [Permissions.Forms.CatalogsRead], "forms",
            [
                new("catalogId", "uuid", true),
                CapabilityParameter.Page with { Required = false },
                CapabilityParameter.PageSize with { Required = false },
                new("search", "string"),
            ])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/forms/catalogs/{id}", "GET api/organization/forms/catalogs/{id}/items"],
            Screen = "business.forms.catalogs.detail",
            ExternalText = ["name", "options.items[].code", "options.items[].text"],
        },
        new(Documents, 1, Access.Business, [Permissions.Forms.RecordsRead], "forms",
            [
                CapabilityParameter.Page with { Required = false },
                CapabilityParameter.PageSize with { Required = false },
                new("documentId", "uuid"),
                new("formId", "uuid"),
                new("search", "string"),
                new("state", "string", Values: Enum.GetNames<FormDocumentState>()),
            ])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["POST api/organization/forms/documents/search", "GET api/organization/forms/documents/{id}"],
            Screen = "business.forms.documents",
            ExternalText = ["items[].fileName", "items[].formName"],
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        return capability.Key switch
        {
            Settings => await ReadSettingsAsync(ct),
            Catalog => await ReadCatalogAsync(arguments, ct),
            Documents => await ReadDocumentsAsync(arguments, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(capability)),
        };
    }

    private async Task<Result<CapabilityData>> ReadSettingsAsync(CancellationToken ct)
    {
        if (tenant.TenantKind != TenantKind.Business || tenant.TenantId is not { } id) return TenantErrors.NotFound;
        var result = await settings.GetOrganizationAsync(ct);
        if (result.IsFailure) return result.Error;
        var row = result.Value;
        var limits = new
        {
            Id = id,
            row.Version,
            row.MaxFileMiB,
            row.PlatformMaxFileMiB,
            row.LoadsPerSpreadsheet,
            row.PlatformLoadsPerSpreadsheet,
            row.PdfPages,
            row.PlatformPdfPages,
            row.RereadsPerPersonPerDay,
            row.PlatformRereadsPerPersonPerDay,
            row.SimilarDocumentsToSuggest,
            row.PlatformSimilarDocumentsToSuggest,
            row.ProposedExpiryDays,
            row.PlatformProposedExpiryDays,
            row.DiscardedRetentionDays,
            row.PlatformDiscardedRetentionDays,
        };
        return CapabilityValue.Of(limits, new(limits, []));
    }

    private async Task<Result<CapabilityData>> ReadCatalogAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var result = await catalogs.GetAsync(arguments.Id("catalogId")!.Value, ct);
        if (result.IsFailure) return result.Error;
        var row = result.Value;

        // Los catálogos dinámicos no tienen opciones propias. Nunca se expande la fuente de personas ni su ejemplo.
        PagedResult<FormCatalogItemRow>? options = null;
        if (row.Source == FormCatalogSource.Manual)
        {
            var page = await catalogs.ListItemsAsync(row.Id, new ListFormCatalogItemsRequest
            {
                Page = arguments.Page,
                PageSize = arguments.PageSize,
                Search = arguments.Text("search"),
            }, ct);
            if (page.IsFailure) return page.Error;
            options = page.Value;
        }

        var catalog = new
        {
            row.Id,
            row.Version,
            row.Name,
            row.Source,
            row.ValueType,
            row.IsActive,
            row.IsProposal,
            row.Usable,
            row.ItemCounts,
            Options = options?.Map(item => new { item.Id, item.Code, item.Text, item.Position, item.IsActive, item.TextRepeated }),
        };
        return CapabilityValue.Of(catalog, new(catalog, []));
    }

    private async Task<Result<CapabilityData>> ReadDocumentsAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        PagedResult<FormDocumentRowResponse> page;
        bool? isReading = null;
        if (arguments.Id("documentId") is { } id)
        {
            if (arguments.Id("formId") is not null || arguments.Text("search") is not null || arguments.Text("state") is not null)
                return new ValidationError(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["documentId"] = [ValidationError.ErrorCode] });
            var detail = await documents.FindAsync(id, ct);
            if (detail.IsFailure) return detail.Error;
            isReading = detail.Value.IsReading;
            page = new([detail.Value.Document], 1, 1, 1);
        }
        else
        {
            var result = await documents.SearchAsync(new FormDocumentSearchRequest
            {
                Page = arguments.Page,
                PageSize = arguments.PageSize,
                Search = arguments.Text("search"),
                Form = arguments.Id("formId"),
                States = arguments.EnumValue<FormDocumentState>("state") is { } state ? [state] : [],
            }, ct);
            if (result.IsFailure) return result.Error;
            page = result.Value;
        }

        // El estado no necesita el remitente, el resumen, los campos extraídos ni enlaces al archivo.
        var metadata = page.Map(row => new
        {
            row.Id,
            row.Version,
            row.FileName,
            row.FormName,
            row.ReceivedAtUtc,
            row.State,
            row.CanReview,
            row.UnreadReason,
            row.ExpiresAtUtc,
            row.DeleteAtUtc,
        });
        return CapabilityValue.Of(new
        {
            metadata.Items,
            metadata.TotalCount,
            metadata.Page,
            metadata.PageSize,
            metadata.HasNext,
            IsReading = isReading,
        }, new(new
        {
            Items = metadata.Items.Take(CapabilityLimits.PageRows).ToArray(),
            metadata.TotalCount,
            metadata.HasNext,
            IsReading = isReading,
            Partial = false,
        }, []));
    }
}
