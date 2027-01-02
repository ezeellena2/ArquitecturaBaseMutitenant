using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms.FormFolderTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Los dos tipos de recurso conservan su titular y su versión incluso al confirmar en dos copias.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormResourceIconHttpTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Active_and_document_reads_keep_the_current_icon_separate_from_the_published_name()
    {
        const string Name = "Pedidos del taller";
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Taller");
        using var owner = client;
        var now = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var draft = FormDefinition.Create(Name, "PED", FormAudience.Employees, "Enviar",
            [new(null, FormQuestionType.ShortText, "Artículo", null, true, 80, null, null, null, null, null, [])], []).Value.ReadDraft();
        var field = draft.Questions[0].FieldId;
        var reading = new FormReading(Name, false, [new(field, "Artículo del pedido", [], null)], [field], null);
        var form = FormDefinition.CreateCopy(Name, "PED", draft with { Reading = reading }).Value;
        var version = FormVersion.Seal(form, 1, ownerId, now).Value;
        var state = FormDefinitionState.Create(form.Id);
        state.LockPrefix(now);
        var publication = FormPublication.Create(form.Id, version.Id, ownerId, now);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, now).IsSuccess);
        await SaveAsync(factory, tenantId, form, version, state, publication);

        var path = FormPath(form.Id);
        var seen = VersionOf(await owner.GetFromJsonAsync<JsonElement>(path, Ct));
        using var change = await PutAsync(owner, path, seen, null, "🚚");
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var reader = scope.ServiceProvider.GetRequiredService<IFormReader>();
        Assert.Null(await reader.FindActiveVersionForAudienceAsync(form.Id, version.Id, [FormAudience.Customers], Ct));
        Assert.Empty(await reader.ListDocumentCandidateVersionsAsync([FormAudience.Customers], null, 1, Ct, form.Id));
        var active = await reader.FindActiveVersionForAudienceAsync(form.Id, version.Id, [FormAudience.Employees], Ct);
        Assert.NotNull(active);
        var document = Assert.Single(await reader.ListDocumentCandidateVersionsAsync([FormAudience.Employees], null, 1, Ct, form.Id));
        Assert.Equal((version.Id, Name), (active.VersionId, active.Name));
        Assert.Equal((version.Id, Name), (document.Version.VersionId, document.Version.Name));
        Assert.Equal(("🚚", "🚚"), (active.Icon, document.Version.Icon));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Concurrent_edits_share_a_lock_and_only_one_change_is_audited(bool catalog)
    {
        const string Name = "Compras del taller";
        var (client, tenant, _) = await FormsTestData.BusinessAsync(factory, "Compras");
        using var owner = client;
        using var replica = factory.WithWebHostBuilder(_ => { });
        var permission = catalog ? Permissions.Forms.CatalogsManage : Permissions.Forms.Manage;
        using var editor = await FormsTestData.MemberAsync(factory, replica, tenant, permission);
        var id = catalog ? (await FormsTestData.CreateManualAsync(factory, tenant, Name, ("H", "Hilo"))).Id
            : IdOf(await CreateDraftFormAsync(owner, Name));
        var path = catalog ? CatalogPath(id) : FormPath(id);
        var version = VersionOf(await owner.GetFromJsonAsync<JsonElement>(path, Ct));
        var previous = await AuditCountAsync(tenant, id);
        await CheckIsolationAsync(tenant, path, version, catalog);
        var key = AdvisoryLockKeys.For(tenant, "forms-catalog", id);
        var (connection, transaction) = catalog ? await FormsTestData.HoldLockAsync(factory, key)
            : await FormsTestData.HoldFormStateAsync(factory, tenant, id);
        Task<HttpResponseMessage> first, second;
        await using (connection)
        await using (transaction)
        {
            first = PutAsync(owner, path, version, null, "👩🏽‍🔧");
            second = PutAsync(editor, path, version, null, "🛠️");
            if (catalog) await FormsTestData.WaitForLockWaitersAsync(factory, key, 2);
            else await FormsTestData.WaitForFormStateWaiterAsync(factory, 2);
            Assert.False(first.IsCompleted || second.IsCompleted);
            await transaction.CommitAsync(Ct);
        }

        using var a = await first;
        using var b = await second;
        Assert.Equal(HttpStatusCode.Conflict, (a.IsSuccessStatusCode ? b : a).StatusCode);
        var saved = await ReadAsync(a.IsSuccessStatusCode ? a : b);
        var icon = a.IsSuccessStatusCode ? "👩🏽‍🔧" : "🛠️";
        var current = VersionOf(saved);
        Assert.NotEqual(version, current);
        Assert.Equal(icon, saved.GetProperty("icon").GetString());
        using var stale = await PutAsync(owner, path, version, null, null);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var wrongValue = await PutAsync(owner, path, current, null, null);
        Assert.Equal(HttpStatusCode.Conflict, wrongValue.StatusCode);
        using var same = await PutAsync(owner, path, current, icon, icon);
        Assert.Equal(current, VersionOf(await ReadAsync(same)));
        var detail = await owner.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.Equal(Name, detail.GetProperty("name").GetString());
        Assert.Equal(icon, detail.GetProperty("icon").GetString());
        Assert.Equal(previous + 1, await AuditCountAsync(tenant, id));
    }

    private async Task CheckIsolationAsync(Guid tenant, string path, uint version, bool catalog)
    {
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, "Otro taller");
        using var outsider = client;
        using var foreign = await PutAsync(outsider, path, version, null, "📎");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var reader = await FormsTestData.MemberAsync(factory, tenant, Permissions.Forms.Read, Permissions.Forms.CatalogsRead,
            catalog ? Permissions.Forms.Manage : Permissions.Forms.CatalogsManage);
        using var denied = await PutAsync(reader, path, version, null, "📎");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    private Task<int> AuditCountAsync(Guid tenant, Guid id) =>
        InTenantAsync(factory, tenant, db => db.Set<AuditEntry>().CountAsync(entry => entry.EntityId == id, Ct));

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string path, uint version, string? expectedIcon, string? icon) =>
        client.PutAsJsonAsync($"{path}/icon", new { version, expectedIcon, icon }, Ct);
}
