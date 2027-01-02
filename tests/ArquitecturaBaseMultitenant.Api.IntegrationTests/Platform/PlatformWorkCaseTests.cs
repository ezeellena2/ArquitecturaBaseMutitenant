using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>
/// TR-09 y TR-10: una organización por vez, con un evento antes de leer, sin que una referencia de otra abra nada. Intervenir pide la versión que se
/// vio, y recuperar archivos hace un solo pedido y nunca toca uno en uso.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class PlatformWorkCaseTests
{
    private const string Root = "/api/platform/stuck-work";
    private const string Orphan = "invitations.check-expiries";
    private static readonly string[] Everything =
        [PlatformPermissions.Jobs.Inspect, PlatformPermissions.Jobs.Review, PlatformPermissions.Jobs.Recover];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_reference_of_one_organization_opens_nothing_in_another_and_each_opening_leaves_one_event()
    {
        await using var app = await StartAsync();
        var (client, account) = await OperatorAsync(app, Everything);
        using var _ = client;
        var north = await OrganizationAsync(app, account, "Norte");
        var south = await OrganizationAsync(app, account, "Sur");
        var northEvent = await FailAsync(app, Orphan, "invitations", north, "review");
        var southEvent = await FailAsync(app, Orphan, "invitations", south, "failed");
        await FailAsync(app, "messaging.drain-outbox", "outbox", null, "failed");
        await FailAsync(app, "assistant.recheck-budget-alerts", "work", null, "failed");

        var key = Guid.NewGuid();
        var opened = await ReadAsync<WorkScopeResponse>(await OpenAsync(client, north, key));
        var repeated = await ReadAsync<WorkScopeResponse>(await OpenAsync(client, north, key));
        Assert.Equal(opened.ExpiresAtUtc, repeated.ExpiresAtUtc);
        var other = await ReadAsync<WorkScopeResponse>(await OpenAsync(client, south));
        var platform = await ReadAsync<WorkScopeResponse>(await OpenAsync(client, null));

        var mine = Assert.Single((await ListAsync(client, opened.Scope)).Items);
        Assert.Equal((WorkState.Review, "invitations"), (mine.State, mine.FunctionKey));
        Assert.Equal(WorkState.Failed, Assert.Single((await ListAsync(client, other.Scope)).Items).State);
        // De Plataforma se ve solo lo que es suyo. El aviso del tope viaja sin organización, pero tiene dueño.
        Assert.Equal("deliveries", Assert.Single((await ListAsync(client, platform.Scope)).Items).FunctionKey);

        Assert.Equal(HttpStatusCode.OK, (await GetAsync(client, $"cases/{mine.CaseRef}", opened.Scope)).StatusCode);
        foreach (var scope in new[] { other.Scope, platform.Scope, "invented", null })
            await AssertProblemAsync(await GetAsync(client, $"cases/{mine.CaseRef}", scope), HttpStatusCode.NotFound, "Platform.StuckWork.CaseNotFound");
        await AssertProblemAsync(await GetAsync(client, $"cases/{northEvent:D}", opened.Scope), HttpStatusCode.NotFound, "Platform.StuckWork.CaseNotFound");
        await AssertProblemAsync(await GetAsync(client, $"cases?cursor={Uri.EscapeDataString(mine.CaseRef)}", opened.Scope),
            HttpStatusCode.NotFound, "Platform.StuckWork.CaseNotFound");
        Assert.NotEqual(northEvent, southEvent);

        // La referencia es de quien la abrió.
        var (colleague, _) = await OperatorAsync(app, Everything);
        using var __ = colleague;
        await AssertProblemAsync(await GetAsync(colleague, "cases", opened.Scope), HttpStatusCode.NotFound, "Platform.StuckWork.CaseNotFound");

        await using var scopeServices = app.Services.CreateAsyncScope();
        var db = scopeServices.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var personal = await db.Tenants.Where(tenant => tenant.Kind == Domain.Tenancy.TenantKind.Personal).Select(tenant => tenant.Id).FirstAsync(Ct);
        await AssertProblemAsync(await OpenAsync(client, personal), HttpStatusCode.NotFound, "Platform.StuckWork.CaseNotFound");
        var events = await db.SecurityEvents.AsNoTracking().Where(item => item.ActorId == account.UserId
            && (item.Type == SecurityEventType.PlatformTenantEntered || item.Type == SecurityEventType.PlatformWorkInspected)).ToListAsync(Ct);
        Assert.Equal([north, south, null], events.OrderBy(item => item.OccurredAtUtc).Select(item => item.TargetTenantId));
        Assert.All(events, item => Assert.Equal("Seguimiento de una incidencia", item.Reason));

        await PlatformOperators.GrantAsync(app.Services, account.UserId, [PlatformPermissions.Jobs.Read], Ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(client, "cases", opened.Scope)).StatusCode);
    }

    [Fact]
    public async Task Only_the_holder_reconciles_an_uncertain_case_and_then_it_stops_asking_for_attention()
    {
        await using var app = await StartAsync();
        var (first, account) = await OperatorAsync(app, Everything);
        var (second, _) = await OperatorAsync(app, Everything);
        using var _f = first;
        using var _s = second;
        var tenant = await OrganizationAsync(app, account, "Norte");
        await FailAsync(app, Orphan, "invitations", tenant, "review");
        var scope = (await ReadAsync<WorkScopeResponse>(await OpenAsync(first, tenant))).Scope;
        var other = (await ReadAsync<WorkScopeResponse>(await OpenAsync(second, tenant))).Scope;
        var reference = Assert.Single((await ListAsync(first, scope)).Items).CaseRef;
        var otherReference = Assert.Single((await ListAsync(second, other)).Items).CaseRef;
        Assert.Equal(1, await AttentionAsync(app));

        var outcome = new { version = 0, outcome = "accepted", reason = "Figura aceptado en el panel del proveedor" };
        await AssertProblemAsync(await PostAsync(first, $"cases/{reference}/reconcile", scope, outcome), HttpStatusCode.Conflict, "Platform.StuckWork.CaseNotTaken");
        var taken = await ReadAsync<WorkCaseFollowUpResponse>(await PostAsync(first, $"cases/{reference}/take", scope, new { version = 0, reason = "Lo miro yo" }));
        Assert.Equal((1, true, true), (taken.Version, taken.Taken, taken.Mine));

        // El segundo llega tarde con lo que había visto, mira de nuevo y ahí sí puede pasárselo.
        await AssertProblemAsync(await PostAsync(second, $"cases/{otherReference}/take", other, new { version = 0, reason = "Lo miro yo" }),
            HttpStatusCode.Conflict, "Platform.StuckWork.CaseChanged");
        var seen = await ReadAsync<WorkCaseDetailResponse>(await GetAsync(second, $"cases/{otherReference}", other));
        Assert.Equal((1, true, false), (seen.FollowUp.Version, seen.FollowUp.Taken, seen.FollowUp.Mine));
        Assert.Equal([WorkCaseAction.Take], seen.Actions);
        await AssertProblemAsync(await PostAsync(second, $"cases/{otherReference}/reconcile", other, outcome with { version = 1 }),
            HttpStatusCode.Conflict, "Platform.StuckWork.CaseNotTaken");
        await ReadAsync<WorkCaseFollowUpResponse>(await PostAsync(second, $"cases/{otherReference}/take", other, new { version = 1, reason = "Sigo yo" }));

        var resolved = await ReadAsync<WorkCaseFollowUpResponse>(
            await PostAsync(second, $"cases/{otherReference}/reconcile", other, outcome with { version = 2 }));
        Assert.Equal((WorkCaseOutcome.Accepted, false), (resolved.Outcome, resolved.Taken));
        Assert.Empty((await ListAsync(first, scope)).Items);
        Assert.Equal(0, await AttentionAsync(app));
        await using var services = app.Services.CreateAsyncScope();
        var changes = await services.ServiceProvider.GetRequiredService<ApplicationDbContext>().SecurityEvents.AsNoTracking()
            .Where(item => item.Type == SecurityEventType.WorkCaseTaken || item.Type == SecurityEventType.WorkCaseReconciled)
            .OrderBy(item => item.OccurredAtUtc).ToListAsync(Ct);
        Assert.Equal(["Lo miro yo", "Sigo yo", "Figura aceptado en el panel del proveedor"], changes.Select(item => item.Reason));
        Assert.All(changes, item => Assert.Equal(tenant, item.TargetTenantId));
    }

    [Fact]
    public async Task Recovering_a_batch_requests_only_what_is_still_released_and_only_once()
    {
        await using var app = await StartAsync();
        var (first, account) = await OperatorAsync(app, Everything);
        var (second, _) = await OperatorAsync(app, Everything);
        using var _f = first;
        using var _s = second;
        var tenant = await OrganizationAsync(app, account, "Norte");
        var stranger = await OrganizationAsync(app, account, "Sur");
        var files = await ReleasedBatchAsync(app, tenant, 4);
        await ReleasedBatchAsync(app, stranger, 2);
        // Uno se llegó a borrar y otro volvió a usarse.
        await ExecuteAsync(app, tenant, """
            DELETE FROM tenant."StoredFiles" WHERE "Id"=$1;
            """, files[0]);
        await ExecuteAsync(app, tenant, """
            UPDATE tenant."StoredFiles" SET "ReleasedAtUtc"=NULL WHERE "Id"=$1;
            """, files[1]);

        var scope = (await ReadAsync<WorkScopeResponse>(await OpenAsync(first, tenant))).Scope;
        var other = (await ReadAsync<WorkScopeResponse>(await OpenAsync(second, tenant))).Scope;
        var item = Assert.Single((await ListAsync(first, scope)).Items);
        Assert.Equal((WorkState.Failed, "files"), (item.State, item.FunctionKey));
        var otherReference = Assert.Single((await ListAsync(second, other)).Items).CaseRef;
        var detail = await ReadAsync<WorkCaseDetailResponse>(await GetAsync(first, $"cases/{item.CaseRef}", scope));
        Assert.Equal((1, 2), (detail.Summary!.Deleted, detail.Summary.Pending));
        Assert.Contains(WorkCaseAction.Recover, detail.Actions);

        var preview = await ReadAsync<WorkCaseRecoveryPreviewResponse>(await GetAsync(first, $"cases/{item.CaseRef}/recovery", scope));
        Assert.Equal((2, 1, 0), (preview.Recoverable, preview.InUse, preview.Busy));
        var late = await ReadAsync<WorkCaseRecoveryPreviewResponse>(await GetAsync(second, $"cases/{otherReference}/recovery", other));
        var body = new { preview = preview.Preview, reason = "El almacén ya volvió" };
        var key = Guid.NewGuid();
        var recovered = await ReadAsync<WorkCaseRecoveryResponse>(await PostAsync(first, $"cases/{item.CaseRef}/recovery", scope, body, key));
        Assert.Equal(2, recovered.Requested);
        Assert.Equal(2, (await ReadAsync<WorkCaseRecoveryResponse>(await PostAsync(first, $"cases/{item.CaseRef}/recovery", scope, body, key))).Requested);
        await AssertProblemAsync(await PostAsync(second, $"cases/{otherReference}/recovery", other, new { preview = late.Preview, reason = "El almacén ya volvió" }),
            HttpStatusCode.Conflict, "Platform.StuckWork.CaseChanged");

        await using var admin = new NpgsqlConnection(app.AdminConnectionString);
        await admin.OpenAsync(Ct);
        await using var requests = new NpgsqlCommand("""
            SELECT file_count FROM dispatch.dispatch_events WHERE contract='files.delete-stored-files' AND tenant_id=$1 AND revision=2
            """, admin) { Parameters = { new() { Value = tenant } } };
        Assert.Equal(2, await requests.ExecuteScalarAsync(Ct));
        await using var services = app.Services.CreateAsyncScope();
        Assert.Equal(1, await services.ServiceProvider.GetRequiredService<ApplicationDbContext>().SecurityEvents
            .CountAsync(row => row.Type == SecurityEventType.WorkCaseRecovered, Ct));
    }

    private static async Task<ApiFactory> StartAsync()
    {
        var app = new ApiFactory { BackgroundJobs = false };
        await app.InitializeAsync();
        return app;
    }

    private static async Task<(HttpClient Client, AccountJourney Account)> OperatorAsync(ApiFactory app, params string[] permissions)
    {
        var client = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(app, client, Ct);
        await PlatformOperators.GrantAsync(app.Services, account.UserId, permissions, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return (client, account);
    }

    private static Task<Guid> OrganizationAsync(ApiFactory app, AccountJourney owner, string name) =>
        OrganizationJourney.StageAsync(app, owner, $"{name} {Guid.NewGuid():N}", Ct);

    /// <summary>Un pedido que salió y terminó mal, como lo deja el receptor.</summary>
    private static async Task<Guid> FailAsync(ApiFactory app, string contract, string queue, Guid? tenant, string status)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync(app, tenant, """
            WITH origin AS (INSERT INTO dispatch.dispatch_owner(origin) VALUES ('panel') ON CONFLICT (origin) DO UPDATE SET origin='panel' RETURNING origin),
            published AS (INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id,inserted_at,published_at,published_by)
                SELECT $1,origin,$1,1,$2,1,$3,'private',$4,now()-interval '2 hours',now()-interval '2 hours',1 FROM origin RETURNING origin,effect_key,revision,tenant_id)
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,attempts,resolved_at,first_unknown_at)
            SELECT origin,effect_key,revision,tenant_id,$5,1,CASE WHEN $5='failed' THEN now()-interval '1 hour' END,
                CASE WHEN $5='review' THEN now()-interval '1 hour' END FROM published
            """, id, contract, queue, tenant, status);
        return id;
    }

    private static async Task<Guid[]> ReleasedBatchAsync(ApiFactory app, Guid tenant, int count)
    {
        var releasedAtUtc = app.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddHours(-3);
        var files = Enumerable.Range(0, count).Select(_ => StoredFile.Create(new StoredFileData("probe", Guid.NewGuid().ToString("N"), null,
            "privado.pdf", "application/pdf", 3, new string('a', 64), null, null), releasedAtUtc)).ToArray();
        var ids = files.Select(file => file.Id).ToArray();
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenant);
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.AddRange(files);
            await db.SaveChangesAsync(ct);
            await services.GetRequiredService<IStoredFileRepository>().MarkReleasedAsync(ids, releasedAtUtc, ct);
            await services.GetRequiredService<IMessageQueue>().SendAsync(new DeleteStoredFiles(tenant, ids), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        await ExecuteAsync(app, tenant, """
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,attempts,resolved_at)
            SELECT origin,effect_key,revision,tenant_id,'failed',3,now() FROM dispatch.dispatch_events
            WHERE contract='files.delete-stored-files' AND tenant_id=$1
            """, tenant);
        return ids;
    }

    private static async Task ExecuteAsync(ApiFactory app, Guid? tenant, string sql, params object?[] values)
    {
        await using var admin = new NpgsqlConnection(app.AdminConnectionString);
        await admin.OpenAsync(Ct);
        await using var transaction = await admin.BeginTransactionAsync(Ct);
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id',$1,true)", admin, transaction) { Parameters = { new() { Value = tenant?.ToString() ?? "" } } })
            await scope.ExecuteNonQueryAsync(Ct);
        await using var command = new NpgsqlCommand(sql, admin, transaction);
        foreach (var value in values)
            command.Parameters.Add(value is null ? new NpgsqlParameter { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Uuid, Value = DBNull.Value } : new NpgsqlParameter { Value = value });
        Assert.True(await command.ExecuteNonQueryAsync(Ct) > 0);
        await transaction.CommitAsync(Ct);
    }

    private static async Task<int> AttentionAsync(ApiFactory app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IWorkSummaryReader>().ReadAsync(Ct)).Functions.Single(row => row.Key == "invitations").Items;
    }

    private static Task<HttpResponseMessage> OpenAsync(HttpClient client, Guid? tenant, Guid? key = null) =>
        PostAsync(client, "scopes", null, tenant is null ? new { kind = "platform", reason = "incident" }
            : (object)new { kind = "business", tenantId = tenant, reason = "incident" }, key);

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string? scope, object body, Guid? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{Root}/{path}") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString("D"));
        if (scope is not null) request.Headers.Add("X-Case-Scope", scope);
        return client.SendAsync(request, Ct);
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string? scope)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"{Root}/{path}");
        if (scope is not null) request.Headers.Add("X-Case-Scope", scope);
        return client.SendAsync(request, Ct);
    }

    private static async Task<CursorResult<WorkCaseResponse>> ListAsync(HttpClient client, string scope) =>
        await ReadAsync<CursorResult<WorkCaseResponse>>(await GetAsync(client, "cases", scope));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == status && body.Contains($"\"{code}\"", StringComparison.Ordinal), $"{(int)response.StatusCode}: {body}");
    }
}
