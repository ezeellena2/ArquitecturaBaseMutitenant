using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>Las lecturas de gestión dan un destino vigente a cada acción sin divulgar textos privados.</summary>
public sealed class FormManagementReadSourceTests
{
    [Fact]
    public async Task Missing_topics_need_both_modules_and_omit_descriptions_and_reviewers()
    {
        var topic = new UnansweredTopicResponse(Guid.NewGuid(), "Licencias", "privado", 3, 2, default,
            UnansweredTopicState.Open, "privado", null, "privado", null, 11);
        var service = InterfaceStub.Of<IFormMissingTopicService>(new()
        {
            [nameof(IFormMissingTopicService.ListAsync)] = args =>
            {
                var request = Assert.IsType<ConversationTopicListRequest>(args[0]);
                Assert.Equal((2, 10, "Lic", ConversationTopicFilter.Open), (request.Page, request.PageSize, request.Search, request.Filter));
                return Task.FromResult(Result.Success(new PagedResult<UnansweredTopicResponse>([topic], 2, 10, 23)));
            },
        });
        var source = new FormMissingTopicReadSource(service);
        var read = Assert.Single(source.Capabilities);
        Assert.Equal("org_form_missing_topics", read.Key);
        Assert.Equal(["forms", "assistant"], read.Modules);
        Assert.Equal(Permissions.Forms.Manage, Assert.Single(read.Permissions));
        Assert.Equal("items[].topic", Assert.Single(read.ExternalText));

        var result = await ExecuteAsync(source, read.Key, """{"page":2,"pageSize":10,"search":"Lic","status":"Open"}""");

        foreach (var page in Channels(result.Value))
        {
            var row = Assert.Single(page.GetProperty("Items").EnumerateArray());
            Assert.Equal(topic.Id, row.GetProperty("Id").GetGuid());
            Assert.Equal(topic.Version, row.GetProperty("Version").GetUInt32());
            Assert.Equal(topic.Topic, row.GetProperty("Topic").GetString());
            Assert.DoesNotContain("privado", page.GetRawText(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Document_search_respects_filters_and_only_reports_metadata_and_review_access()
    {
        var id = Guid.NewGuid();
        var document = new FormDocumentRowResponse(Guid.NewGuid(), "Factura.pdf", "application/pdf", "Compras",
            new(default, Guid.NewGuid(), "privado"), default, FormDocumentState.Proposed, "privado", null, null, null, null,
            null, null, null, false, 6);
        var source = Management(documents: InterfaceStub.Of<IFormDocumentQueryService>(new()
        {
            [nameof(IFormDocumentQueryService.SearchAsync)] = args =>
            {
                var request = Assert.IsType<FormDocumentSearchRequest>(args[0]);
                Assert.Equal(id, request.Form);
                Assert.Equal((1, 10, "Factura"), (request.Page, request.PageSize, request.Search));
                Assert.Equal(document.State, Assert.Single(request.States));
                return Task.FromResult(Result.Success(new PagedResult<FormDocumentRowResponse>([document], 1, 10, 1)));
            },
            [nameof(IFormDocumentQueryService.FindAsync)] = args =>
            {
                Assert.Equal(document.Id, args[0]);
                return Task.FromResult(Result.Success(new FormDocumentDetailResponse(document, id, null,
                    "privado", [], null, [], null, true, false)));
            },
        }));
        var read = source.Capabilities.Single(item => item.Key == "org_form_documents");
        Assert.Equal(Permissions.Forms.RecordsRead, Assert.Single(read.Permissions));
        Assert.Contains("items[].fileName", read.ExternalText);

        var list = await ExecuteAsync(source, read.Key,
            $$"""{"formId":"{{id}}","page":1,"pageSize":10,"search":"Factura","state":"Proposed"}""");
        var detail = await ExecuteAsync(source, read.Key, $$"""{"documentId":"{{document.Id}}"}""");

        foreach (var page in Channels(list.Value).Concat(Channels(detail.Value)))
        {
            Assert.DoesNotContain("privado", page.GetRawText(), StringComparison.Ordinal);
            var row = Assert.Single(page.GetProperty("Items").EnumerateArray());
            Assert.Equal(document.Id, row.GetProperty("Id").GetGuid());
            Assert.Equal(document.Version, row.GetProperty("Version").GetUInt32());
            Assert.False(row.GetProperty("CanReview").GetBoolean());
        }
        Assert.All(Channels(detail.Value), row => Assert.True(row.GetProperty("IsReading").GetBoolean()));
    }

    [Fact]
    public async Task Settings_only_identify_the_current_organization_even_before_its_first_edit()
    {
        var id = Guid.NewGuid();
        var tenant = InterfaceStub.Of<ITenantContext>(new() { ["get_TenantKind"] = _ => TenantKind.Business, ["get_TenantId"] = _ => id });
        var settings = InterfaceStub.Of<IFormSettingsService>(new()
        {
            [nameof(IFormSettingsService.GetOrganizationAsync)] = _ =>
                Task.FromResult(Result.Success(new FormOrganizationSettingsResponse(7, 11, 0) { PdfPages = 3, PlatformPdfPages = 6 })),
        });
        var source = Management(tenant, settings);
        var read = source.Capabilities.Single(item => item.Key == "org_form_settings");
        Assert.Empty(read.Parameters);
        Assert.Equal(Permissions.Forms.Read, Assert.Single(read.Permissions));

        var result = await ExecuteAsync(source, read.Key, "{}");

        foreach (var row in Channels(result.Value))
        {
            Assert.Equal(id, row.GetProperty("Id").GetGuid());
            Assert.Equal(0u, row.GetProperty("Version").GetUInt32());
            Assert.Equal(3, row.GetProperty("PdfPages").GetInt32());
            Assert.Equal(6, row.GetProperty("PlatformPdfPages").GetInt32());
        }

        var missing = InterfaceStub.Of<ITenantContext>(new() { ["get_TenantKind"] = _ => null });
        Assert.Equal(TenantErrors.NotFound, (await ExecuteAsync(Management(missing), read.Key, "{}")).Error);
    }

    [Theory]
    [InlineData(FormCatalogSource.Manual)]
    [InlineData(FormCatalogSource.Members)]
    public async Task Catalog_identifies_the_write_target_and_pages_only_manual_options(FormCatalogSource kind)
    {
        var catalog = Catalog(kind);
        var option = new FormCatalogItemRow(Guid.NewGuid(), "R1", "Rueda", "privado", null, 14, true, false, FormCatalogItemRow.NoFields, null);
        var source = Management(catalogs: InterfaceStub.Of<IFormCatalogService>(new()
        {
            [nameof(IFormCatalogService.GetAsync)] = args =>
            {
                Assert.Equal(catalog.Id, args[0]);
                return Task.FromResult(Result.Success(catalog));
            },
            [nameof(IFormCatalogService.ListItemsAsync)] = args =>
            {
                Assert.Equal(FormCatalogSource.Manual, kind);
                Assert.Equal(catalog.Id, args[0]);
                var request = Assert.IsType<ListFormCatalogItemsRequest>(args[1]);
                Assert.Equal((2, 10, "R"), (request.Page, request.PageSize, request.Search));
                return Task.FromResult(Result.Success(new PagedResult<FormCatalogItemRow>([option], 2, 10, 23)));
            },
        }));
        var read = source.Capabilities.Single(item => item.Key == "org_form_catalog");
        Assert.Equal(Permissions.Forms.CatalogsRead, Assert.Single(read.Permissions));
        Assert.Contains("options.items[].text", read.ExternalText);

        var result = await ExecuteAsync(source, read.Key, $$"""{"catalogId":"{{catalog.Id}}","page":2,"pageSize":10,"search":"R"}""");

        foreach (var row in Channels(result.Value))
        {
            Assert.Equal(catalog.Id, row.GetProperty("Id").GetGuid());
            Assert.Equal(catalog.Version, row.GetProperty("Version").GetUInt32());
            Assert.DoesNotContain("privado", row.GetRawText(), StringComparison.Ordinal);
            var page = row.GetProperty("Options");
            if (kind != FormCatalogSource.Manual)
            {
                Assert.Equal(JsonValueKind.Null, page.ValueKind);
                continue;
            }

            Assert.True(page.GetProperty("HasNext").GetBoolean());
            var item = Assert.Single(page.GetProperty("Items").EnumerateArray());
            Assert.Equal(option.Id, item.GetProperty("Id").GetGuid());
            Assert.Equal(option.Text, item.GetProperty("Text").GetString());
        }
    }

    [Fact]
    public async Task The_catalog_screen_can_load_its_record_by_id_alone()
    {
        var catalog = Catalog(FormCatalogSource.Manual);
        var source = Management(catalogs: InterfaceStub.Of<IFormCatalogService>(new()
        {
            [nameof(IFormCatalogService.GetAsync)] = _ => Task.FromResult(Result.Success(catalog)),
            [nameof(IFormCatalogService.ListItemsAsync)] = args =>
            {
                var request = Assert.IsType<ListFormCatalogItemsRequest>(args[1]);
                Assert.Equal((1, CapabilityLimits.PageRows), (request.Page, request.PageSize));
                return Task.FromResult(Result.Success(PagedResult.Empty<FormCatalogItemRow>(request)));
            },
        }));
        var screen = new FormScreenSource().Screens.Single(item => item.Key == "business.forms.catalogs.detail");
        var record = Assert.IsType<AssistantScreenRecord>(screen.Record);
        var read = source.Capabilities.Single(item => item.Key == record.Read && item.Version == record.Version);
        Assert.Equal(screen.Key, read.Screen!.Key);
        var arguments = JsonSerializer.SerializeToElement(new Dictionary<string, Guid> { [record.Parameter] = catalog.Id });
        Assert.True(CapabilityArguments.IsValid(arguments, read.Parameters));

        var result = await ExecuteAsync(source, read.Key, arguments.GetRawText());

        Assert.All(Channels(result.Value), row => Assert.Equal(catalog.Id, row.GetProperty("Id").GetGuid()));
    }

    [Fact]
    public async Task A_denied_option_page_returns_the_service_error_instead_of_an_empty_catalog()
    {
        var denied = Error.Forbidden("Http.Forbidden", "Not allowed.");
        var catalog = Catalog(FormCatalogSource.Manual);
        var source = Management(catalogs: InterfaceStub.Of<IFormCatalogService>(new()
        {
            [nameof(IFormCatalogService.GetAsync)] = _ => Task.FromResult(Result.Success(catalog)),
            [nameof(IFormCatalogService.ListItemsAsync)] = _ => Task.FromResult(Result.Failure<PagedResult<FormCatalogItemRow>>(denied)),
        }));

        var result = await ExecuteAsync(source, "org_form_catalog", $$"""{"catalogId":"{{catalog.Id}}","page":1,"pageSize":10}""");

        Assert.Equal(denied, result.Error);
    }

    [Fact]
    public async Task A_document_from_another_organization_does_not_fall_back_to_search()
    {
        var source = Management(documents: InterfaceStub.Of<IFormDocumentQueryService>(new()
        {
            [nameof(IFormDocumentQueryService.FindAsync)] = _ =>
                Task.FromResult(Result.Failure<FormDocumentDetailResponse>(FormDocumentErrors.NotFound)),
        }));

        var result = await ExecuteAsync(source, "org_form_documents", $$"""{"documentId":"{{Guid.NewGuid()}}"}""");

        Assert.Equal(FormDocumentErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task A_document_id_cannot_silently_override_a_filter()
    {
        var result = await ExecuteAsync(Management(), "org_form_documents", $$"""{"documentId":"{{Guid.NewGuid()}}","state":"Received"}""");

        Assert.Contains("documentId", Assert.IsType<ValidationError>(result.Error).Errors.Keys);
    }

    private static FormCatalogResponse Catalog(FormCatalogSource kind) =>
        new(Guid.NewGuid(), "Repuestos", "privado", kind, FormCatalogValueType.Text,
            null, null, null, new(Guid.NewGuid(), "privado", null), true, true, null, false, new(23, 21), default, "privado", 17, [],
            FormCatalogPresentationDetail.Default, FormCatalogPresentationIssues.None, null);

    private static FormManagementReadSource Management(ITenantContext? tenant = null, IFormSettingsService? settings = null,
        IFormCatalogService? catalogs = null, IFormDocumentQueryService? documents = null) =>
        new FormManagementReadSource(tenant!, settings!, catalogs!, documents!);

    private static Task<Result<CapabilityData>> ExecuteAsync(IReadCapabilitySource source, string key, string json) =>
        source.ExecuteAsync(source.Capabilities.Single(read => read.Key == key),
            new CapabilityArguments(JsonSerializer.Deserialize<JsonElement>(json)), TestContext.Current.CancellationToken);

    private static JsonElement[] Channels(CapabilityData value) =>
        [JsonSerializer.SerializeToElement<object>(value).GetProperty("Value"), JsonSerializer.SerializeToElement(value.AssistantProjection!.Data)];
}
