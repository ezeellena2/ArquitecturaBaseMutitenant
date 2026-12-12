using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormRuleManagementTests(ApiFactory factory)
{
    [Fact]
    public async Task Rules_leave_the_draft_intact_and_expose_the_published_version_separately()
    {
        var ct = TestContext.Current.CancellationToken;
        var (client, tenant, ownerId) = await FormsTestData.BusinessAsync(factory, "Editor de reglas");
        using var owner = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Proveedores", ("N", "Proveedor norte"));
        using var create = new HttpRequestMessage(HttpMethod.Post, FormsTestData.Forms)
        {
            Content = JsonContent.Create(new
            {
                name = "Visita",
                prefix = "VIS",
                audience = "Employees",
                submitLabel = "Enviar",
                questions = new[] { new { type = "Choice", label = "Proveedor", catalogId = catalog.Id, required = false } }
            }),
        };
        create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var created = await owner.SendAsync(create, ct);
        created.EnsureSuccessStatusCode();
        var draft = await created.Content.ReadFromJsonAsync<JsonElement>(ct);
        var formId = draft.GetProperty("id").GetGuid();
        var fieldId = draft.GetProperty("questions")[0].GetProperty("fieldId").GetGuid();
        var url = $"{FormsTestData.Forms}/{formId:D}/rules";
        var initial = await owner.GetFromJsonAsync<JsonElement>(url, ct);
        Assert.False(initial.GetProperty("hasPublishedVersion").GetBoolean());
        Assert.Equal(1, initial.GetProperty("questions").GetArrayLength());
        var choices = await owner.GetFromJsonAsync<JsonElement>($"{url}/questions/{fieldId:D}/options", ct);
        var itemId = choices.GetProperty("items")[0].GetProperty("id").GetGuid();
        var rules = new[]
        {
            new { @event = "Received", conditions = new[] { new { fieldId, @operator = "in", values = new[] { itemId.ToString("D") } } },
                actions = new[] { new { kind = "BuildPdf" } } },
        };
        using var saved = await owner.PutAsJsonAsync(url, new { revision = 0, rules }, ct);
        saved.EnsureSuccessStatusCode();
        Assert.Equal(1, (await saved.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("revision").GetInt32());
        var revisions = await owner.GetFromJsonAsync<JsonElement>($"{url}/revisions", ct);
        var revision = Assert.Single(revisions.GetProperty("items").EnumerateArray());
        Assert.Equal(1, revision.GetProperty("revision").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(revision.GetProperty("savedBy").GetString()));
        using var unchanged = await owner.PutAsJsonAsync(url, new { revision = 1, rules }, ct);
        unchanged.EnsureSuccessStatusCode();
        Assert.Equal(1, (await unchanged.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("revision").GetInt32());
        using var stale = await owner.PutAsJsonAsync(url, new { revision = 0, rules }, ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var stillDraft = await owner.GetFromJsonAsync<JsonElement>($"{FormsTestData.Forms}/{formId:D}", ct);
        Assert.Equal(draft.GetProperty("version").GetUInt32(), stillDraft.GetProperty("version").GetUInt32());
        await FormsTestData.PublishWithRecordsAsync(factory, tenant, formId, ownerId, 0, TimeProvider.System.GetUtcNow().UtcDateTime, (_, _) => []);
        Assert.True((await owner.GetFromJsonAsync<JsonElement>(url, ct)).GetProperty("hasPublishedVersion").GetBoolean());

        using var editor = await FormsTestData.MemberAsync(factory, tenant, Permissions.Forms.RulesManage);
        using var forbidden = await editor.PutAsJsonAsync(url, new
        {
            revision = 1,
            rules = new[]
            { new { @event = "Received", conditions = Array.Empty<object>(), actions = new[]
                { new { kind = "NotifySubmitter", text = $"{{{fieldId:D}}}" } } } }
        }, ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(FormRuleErrors.RecordsReadRequired.Code,
            (await forbidden.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString());

        await WithdrawAsync(tenant, itemId, ct);
        using var withdrawn = await owner.PutAsJsonAsync(url, new { revision = 1, rules }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, withdrawn.StatusCode);
        var problem = await withdrawn.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(FormRuleErrors.OptionUnavailable.Code, problem.GetProperty("code").GetString());
        Assert.Contains("Proveedor norte", problem.GetProperty("errors").ToString(), StringComparison.Ordinal);
        var history = await owner.GetFromJsonAsync<JsonElement>($"{url}/revisions/1", ct);
        var option = history.GetProperty("selectedOptions").GetProperty("questionOptions")[0];
        Assert.Equal("Proveedor norte", option.GetProperty("label").GetString());
        Assert.False(option.GetProperty("available").GetBoolean());
        using var clear = await owner.PutAsJsonAsync(url, new { revision = 1, rules = Array.Empty<object>() }, ct);
        clear.EnsureSuccessStatusCode();
        Assert.Equal(2, (await clear.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("revision").GetInt32());
    }

    private async Task WithdrawAsync(Guid tenantId, Guid itemId, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var item = await db.Set<FormCatalogItem>().SingleAsync(row => row.Id == itemId, token);
            item.Deactivate();
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess);
    }
}
