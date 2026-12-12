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
public sealed class FormRecordVoidTests(ApiFactory factory)
{
    private static readonly DateTime ReceivedAtUtc = new(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_member_can_void_their_own_pending_response_and_no_other_response()
    {
        var (ownerClient, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Anulación propia");
        using var owner = ownerClient;
        using var member = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, member, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        await FormsTestData.GrantAsync(factory, tenantId, memberId, Permissions.Forms.RecordsRead, Permissions.Forms.RecordsCreate);
        await AccountJourney.AuthorizeAsync(member, "business", Ct, tenantId);

        var (formId, _, records) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, account.UserId,
            "Visita", "VIS", 2, ReceivedAtUtc);
        var recordId = records[0];
        var (otherForm, _, other) = await FormsTestData.SeedPublishedFormAsync(factory, tenantId, ownerId,
            "Otra visita", "OTR", 1, ReceivedAtUtc);
        var task = FormApprovalTask.Create(formId, recordId, Guid.NewGuid(), ReceivedAtUtc, false, true);
        await InTenantAsync(tenantId, async (services, db) =>
        {
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var own = await db.Set<FormRecord>().Where(record => records.Contains(record.Id)).ToArrayAsync(ct);
                own.Single(record => record.Id == recordId).RequestApproval();
                own.Single(record => record.Id == records[1]).ResolveApproval(approved: true);
                db.Add(task);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess);
        });

        var path = $"{FormsTestData.Forms}/{formId:D}";
        var details = await member.GetFromJsonAsync<JsonElement>($"{path}/records/{recordId:D}", Ct);
        var version = details.GetProperty("version").GetUInt32();
        Assert.True(details.GetProperty("canVoid").GetBoolean());
        Assert.True(details.GetProperty("canCorrect").GetBoolean());
        var body = new { version, reason = "La respuesta era duplicada" };

        using var forbidden = await FormsTestData.PostIdempotentAsync(member, $"{path}/records/{recordId:D}/void", body);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var missing = await FormsTestData.PostIdempotentAsync(member,
            $"{FormsTestData.Forms}/{otherForm:D}/own-records/{other[0]:D}/void", body);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var approved = await FormsTestData.PostIdempotentAsync(member, $"{path}/own-records/{records[1]:D}/void", body);
        Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);

        var ownPath = $"{path}/own-records/{recordId:D}";
        using var stale = await FormsTestData.PostIdempotentAsync(member, $"{ownPath}/void", new { version = version + 1, body.reason });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var missingReason = await FormsTestData.PostIdempotentAsync(member, $"{ownPath}/void", new { version, reason = " " });
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);

        using var success = await FormsTestData.PostIdempotentAsync(member, $"{ownPath}/void", body);
        Assert.True(success.IsSuccessStatusCode, await success.Content.ReadAsStringAsync(Ct));
        var changed = await member.GetFromJsonAsync<JsonElement>(ownPath, Ct);
        Assert.Equal("Voided", changed.GetProperty("state").GetString());
        Assert.Equal(body.reason, changed.GetProperty("voided").GetProperty("reason").GetString());
        Assert.False(changed.TryGetProperty("canVoid", out _));
        using var audit = new HttpRequestMessage(HttpMethod.Get, "/api/organization/audit?period=all");
        audit.Headers.AcceptLanguage.ParseAdd("es-AR");
        using var audited = await owner.SendAsync(audit, Ct);
        audited.EnsureSuccessStatusCode();
        var entries = await audited.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var entry = Assert.Single(entries.GetProperty("items").EnumerateArray(),
            row => row.GetProperty("entityType").GetString() == nameof(FormRecord));
        Assert.Equal("Anuló una respuesta", entry.GetProperty("actionText").GetString());
        Assert.Equal("una respuesta", entry.GetProperty("entityText").GetString());
        await InTenantAsync(tenantId, async (_, db) => Assert.Equal(FormApprovalState.Closed,
            await db.Set<FormApprovalTask>().Where(row => row.Id == task.Id).Select(row => row.State).SingleAsync(Ct)));
    }

    private async Task InTenantAsync(Guid tenantId, Func<IServiceProvider, ApplicationDbContext, Task> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await work(services, services.GetRequiredService<ApplicationDbContext>());
    }
}
