using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task Entry_requires_a_signed_in_member_with_creation_permission_and_enabled_forms()
    {
        var path = FormsTestData.Forms + "/entry";
        using var anonymous = FormsTestData.Client(factory);
        using var unauthenticated = await anonymous.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Permisos de carga");
        using var owner = client;
        using var noPermission = await FormsTestData.MemberAsync(factory, tenantId, permission: null);
        using var forbidden = await noPermission.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var noModule = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, noModule, Ct);
        var disabledTenantId = await OrganizationJourney.StageAsync(factory, account, "Carga sin módulo", Ct);
        await AccountJourney.AuthorizeAsync(noModule, "business", Ct, disabledTenantId);
        using var disabled = await noModule.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, disabled.StatusCode);
    }

    [Fact]
    public async Task Entry_list_and_sheet_count_only_the_members_own_responses()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Respuestas propias");
        using var owner = client;
        var (form, version, questions) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Visita", "PRP",
            FormAudience.Employees, [new { type = "ShortText", label = "Nota", required = true }]);
        var (customerForm, _, _) = await CreateAndActivateFormAsync(owner, tenantId, ownerId, "Encuesta", "CLI",
            FormAudience.Customers, [new { type = "ShortText", label = "Opinión", required = true }]);
        var field = questions[0].GetProperty("fieldId").GetGuid();
        var capture = new StructuredRecordCapture($"whatsapp:{Guid.NewGuid():D}", form, version, StructuredRecipient.Member(ownerId),
            TimeProvider.System.GetUtcNow().UtcDateTime, [new StructuredCapturedValue(field, Text: "Solo para quien respondió")]);
        var recordId = (await CaptureInScopeAsync(tenantId, capture)).Value.RecordId;
        using var colleague = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate);

        var list = await colleague.GetFromJsonAsync<JsonElement>($"{FormsTestData.Forms}/entry?sort=-ownCount", Ct);
        var active = list.GetProperty("items").EnumerateArray().ToArray();
        var listed = Assert.Single(active, item => item.GetProperty("id").GetGuid() == form);
        Assert.Equal(0, listed.GetProperty("ownCount").GetInt32());
        Assert.True(listed.GetProperty("canLoad").GetBoolean());
        Assert.False(Assert.Single(active, item => item.GetProperty("id").GetGuid() == customerForm).GetProperty("canLoad").GetBoolean());

        var path = $"{FormsTestData.Forms}/{form:D}/own-records";
        var columns = await colleague.GetFromJsonAsync<JsonElement>(path + "/columns", Ct);
        Assert.True(columns.GetProperty("canLoad").GetBoolean());
        using var scopedSearch = await colleague.PostAsJsonAsync(path + "/search", new { }, Ct);
        scopedSearch.EnsureSuccessStatusCode();
        var page = await scopedSearch.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(0, page.GetProperty("totalCount").GetInt32());
        using var forbidden = await colleague.GetAsync(path + $"/{recordId:D}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);
        using var foreignNavigation = await colleague.PostAsJsonAsync(path + $"/{recordId:D}/navigation", new { }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreignNavigation.StatusCode);
        using var facets = await colleague.PostAsJsonAsync(path + "/facets", new { dimensions = new[] { "respondent" } }, Ct);
        facets.EnsureSuccessStatusCode();
        Assert.Equal(0, (await facets.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("total").GetInt32());
        using var options = await colleague.PostAsJsonAsync(path + "/facet-options", new { dimension = "respondent" }, Ct);
        options.EnsureSuccessStatusCode();
        Assert.Empty((await options.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("items").EnumerateArray());

        using var ownerSearch = await owner.PostAsJsonAsync(path + "/search", new { }, Ct);
        ownerSearch.EnsureSuccessStatusCode();
        var ownPage = await ownerSearch.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(recordId, Assert.Single(ownPage.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());

        using var deactivated = await owner.PostAsync($"{FormsTestData.Forms}/{form:D}/deactivation", null, Ct);
        deactivated.EnsureSuccessStatusCode();
        var closedRoute = $"{FormsTestData.Forms}/entry?status=deactivated&sort=-lastOwnAtUtc";
        var closed = await owner.GetFromJsonAsync<JsonElement>(closedRoute, Ct);
        var last = Assert.Single(closed.GetProperty("items").EnumerateArray());
        Assert.Equal(recordId, last.GetProperty("lastOwn").GetProperty("id").GetGuid());
        Assert.Equal("PRP-000001", last.GetProperty("lastOwn").GetProperty("displayNumber").GetString());
        Assert.False(last.GetProperty("canLoad").GetBoolean());
        var hidden = await colleague.GetFromJsonAsync<JsonElement>(closedRoute, Ct);
        Assert.Empty(hidden.GetProperty("items").EnumerateArray());
        var ownedColumns = await owner.GetFromJsonAsync<JsonElement>(path + "/columns", Ct);
        Assert.False(ownedColumns.GetProperty("canLoad").GetBoolean());
        Assert.True(ownedColumns.GetProperty("deactivatedAtUtc").TryGetDateTime(out _));
    }

    [Fact]
    public async Task Own_file_download_rechecks_permission_after_the_private_stream_opens()
    {
        var (tenantId, capture, fieldId) = await CreateFileCaptureAsync();
        using var member = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, member, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        await FormsTestData.GrantAsync(factory, tenantId, memberId, Permissions.Forms.RecordsCreate);
        await AccountJourney.AuthorizeAsync(member, "business", Ct, tenantId);
        var staged = await StageFileAsync(tenantId, fieldId, 0);
        var saved = await CaptureInScopeAsync(tenantId, capture with
        {
            Respondent = StructuredRecipient.Member(account.UserId),
            Files = [staged],
        });
        Assert.True(saved.IsSuccess);
        var recordId = saved.Value.RecordId;
        var recordPath = $"{FormsTestData.Forms}/{capture.DefinitionId:D}/own-records/{recordId:D}";
        var record = await member.GetFromJsonAsync<JsonElement>(recordPath, Ct);
        var value = record.GetProperty("values").GetProperty(fieldId.ToString("D"));
        var fileId = Assert.Single(value.GetProperty("files").EnumerateArray()).GetProperty("id").GetGuid();
        var path = $"{recordPath}/files/{fileId:D}";
        await AssertInlineFileAsync(member, path + "/content", FileMediaTypes.Png, "entrada.png", staged.File.StorageKey);
        await AssertInlineFileAsync(member, path + "/thumbnail", FileMediaTypes.Jpeg, "entrada.jpg", staged.File.ThumbnailKey!);

        using var colleague = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsCreate, Permissions.Forms.RecordsRead);
        await AssertFileNotFoundAsync(colleague, path + "/content");

        var gate = new OwnFileReadGate(staged.File.StorageKey);
        var original = factory.Services.GetRequiredService<IFileStore>();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(gate);
            services.AddScoped<RolePermissionCache>();
            services.Replace(ServiceDescriptor.Scoped<IRolePermissionCache, OwnFilePermissionCache>());
            services.Replace(ServiceDescriptor.Singleton<IFileStore>(new RevokingOwnFileStore(original, gate)));
            services.Replace(ServiceDescriptor.Singleton(factory.Services.GetRequiredService<IFileStoreMaintenance>()));
        }));
        using var downloading = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        downloading.DefaultRequestHeaders.Authorization = member.DefaultRequestHeaders.Authorization;
        await AssertFileNotFoundAsync(downloading, path + "/content");
        Assert.NotNull(gate.Stream);
        Assert.False(gate.Stream.CanRead);
    }

    private sealed class OwnFileReadGate(string key)
    {
        public string Key { get; } = key;
        public Stream? Stream { get; set; }
    }

    private sealed class OwnFilePermissionCache(RolePermissionCache inner, OwnFileReadGate gate) : IRolePermissionCache
    {
        public async Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid tenantId, Guid userId, CancellationToken ct)
        {
            var permissions = await inner.GetOrganizationPermissionsAsync(tenantId, userId, ct);
            return gate.Stream is null ? permissions : [.. permissions.Where(permission => permission != Permissions.Forms.RecordsCreate)];
        }

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetCompanyPermissionsAsync(Guid tenantId, Guid userId, CancellationToken ct) =>
            inner.GetCompanyPermissionsAsync(tenantId, userId, ct);
    }

    private sealed class RevokingOwnFileStore(IFileStore inner, OwnFileReadGate gate) : IFileStore
    {
        public Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken ct) => inner.PutAsync(file, content, ct);

        public async Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct)
        {
            var stream = await inner.OpenReadAsync(storageKey, ct);
            if (storageKey == gate.Key) gate.Stream = stream;
            return stream;
        }

        public Task DeleteAsync(string storageKey, CancellationToken ct) => inner.DeleteAsync(storageKey, ct);
    }
}
