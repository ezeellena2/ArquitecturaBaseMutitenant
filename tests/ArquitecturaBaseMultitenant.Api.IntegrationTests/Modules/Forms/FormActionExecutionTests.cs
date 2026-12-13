using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed partial class FormActionExecutionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Approval_views_agree_and_an_approver_without_record_read_only_sees_the_task_metadata()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Cola de aprobaciones");
        using var author = owner;
        using var approver = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, approver, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        var role = Role.Create("Supervisor", null, RoleScope.Organization, null, [Permissions.Forms.ApprovalsDecide]).Value;
        var root = factory.Services;
        var setup = await InTenantAsync(root, tenantId, provider => provider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(_ =>
            {
                var db = provider.GetRequiredService<ApplicationDbContext>();
                db.AddRange(role, RoleAssignment.Assign(memberId, role.Id, RoleScope.Organization, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(setup.IsSuccess);
        await AccountJourney.AuthorizeAsync(approver, "business", Ct, tenantId);

        var capture = await PrepareCaptureAsync(root, tenantId, ownerId,
            [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.RequestApproval) { RoleId = role.Id }])]);
        foreach (var input in new[] { capture, capture with { SourceKey = $"whatsapp:{Guid.NewGuid():N}" } })
        {
            var saved = await AsCaptureScopeAsync(root, tenantId,
                services => services.GetRequiredService<IFormRecordService>().CaptureAsync(input, Ct));
            Assert.True(saved.IsSuccess, saved.Error.Code);
            var action = Assert.Single(await ActionsAsync(root, tenantId, saved.Value.RecordId));
            var delivered = await DeliverAsync(root, tenantId, new ExecuteFormAction(tenantId, action.Id));
            Assert.True(delivered.IsSuccess, delivered.Error.Code);
        }

        var formId = capture.DefinitionId;
        var pending = await GetAsync(approver, $"{FormsTestData.Forms}/pending?search=Visita");
        var item = Assert.Single(pending.GetProperty("items").EnumerateArray());
        Assert.Equal(formId, item.GetProperty("id").GetGuid());
        Assert.Equal(2, item.GetProperty("pending").GetInt32());
        var mine = await GetAsync(author, $"{FormsTestData.Forms}?status=pendingApproval&sort=-pending");
        Assert.Empty(mine.GetProperty("items").EnumerateArray());

        var path = $"{FormsTestData.Forms}/{formId:D}/approvals";
        var queue = (await GetAsync(approver, path)).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, queue.Length);
        Assert.All(queue, row =>
        {
            Assert.Equal(JsonValueKind.Null, row.GetProperty("respondent").ValueKind);
            Assert.False(row.TryGetProperty("values", out _));
        });
        var first = queue[0].GetProperty("taskId").GetGuid();
        var next = await GetAsync(approver, $"{path}/{first:D}/continuation?direction=next&limit=1");
        Assert.Equal(1, next.GetProperty("position").GetInt32());
        Assert.Equal(2, next.GetProperty("total").GetInt32());
        Assert.Equal(queue[1].GetProperty("taskId").GetGuid(),
            Assert.Single(next.GetProperty("items").EnumerateArray()).GetProperty("taskId").GetGuid());
        var detail = await GetAsync(approver, $"{path}/{first:D}");
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("respondent").ValueKind);
        var recordId = detail.GetProperty("recordId").GetGuid();
        var version = detail.GetProperty("version").GetUInt32();
        var workflowPath = $"{FormsTestData.Forms}/{formId:D}/records/{recordId:D}/workflow";
        var workflow = await GetAsync(author, workflowPath);
        Assert.Equal(1, workflow.GetProperty("ruleRevision").GetInt32());
        Assert.Equal("Supervisor", workflow.GetProperty("approval").GetProperty("roleName").GetString());
        Assert.False(workflow.GetProperty("approval").GetProperty("canDecide").GetBoolean());
        using (var privateData = await approver.GetAsync(workflowPath, Ct))
            Assert.Equal(HttpStatusCode.Forbidden, privateData.StatusCode);
        using (var wrongRole = await DecideAsync(author))
        {
            Assert.Equal(HttpStatusCode.Forbidden, wrongRole.StatusCode);
            Assert.Equal("Forms.Approval.RoleRequired",
                (await wrongRole.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }

        var notifications = await GetAsync(approver, "/api/notifications");
        var notice = Assert.Single(notifications.GetProperty("items").EnumerateArray(),
            row => row.GetProperty("kind").GetString() == "formApprovals");
        Assert.Equal("2", notice.GetProperty("params").GetProperty("count").GetString());
        Assert.Equal($"/org/formularios/{formId:D}/respuestas?vista=por-aprobar&respuesta={first:D}", notice.GetProperty("link").GetString());
        var home = await GetAsync(approver, "/api/home");
        var pendingGroup = Assert.Single(home.GetProperty("pendingGroups").EnumerateArray(),
            row => row.GetProperty("kind").GetString() == "formApproval");
        Assert.Equal(formId, Assert.Single(pendingGroup.GetProperty("items").EnumerateArray()).GetProperty("targetId").GetGuid());

        using var approval = await DecideAsync(approver);
        Assert.Equal(HttpStatusCode.OK, approval.StatusCode);
        Assert.Single((await GetAsync(approver, path)).GetProperty("items").EnumerateArray());
        var decided = await GetAsync(author, workflowPath);
        Assert.Equal("Approved", decided.GetProperty("approval").GetProperty("state").GetString());
        var decision = Assert.Single(decided.GetProperty("activity").EnumerateArray(), row => row.GetProperty("kind").GetString() == "Decision");
        Assert.False(string.IsNullOrWhiteSpace(decision.GetProperty("actor").GetString()));

        static async Task<JsonElement> GetAsync(HttpClient client, string url)
        {
            using var response = await client.GetAsync(url, Ct);
            Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        }

        async Task<HttpResponseMessage> DecideAsync(HttpClient client)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{FormsTestData.Forms}/{formId:D}/records/{recordId:D}/decision")
            {
                Content = JsonContent.Create(new { decision = "Approve", version }),
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            return await client.SendAsync(request, Ct);
        }
    }

    [Fact]
    public async Task A_decision_waits_for_a_membership_change_in_flight_and_then_an_inactive_member_cannot_decide()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Aprobación y baja");
        using var author = owner;
        using var approver = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, approver, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        var role = Role.Create("Supervisor", null, RoleScope.Organization, null, [Permissions.Forms.ApprovalsDecide]).Value;
        var root = factory.Services;
        var setup = await InTenantAsync(root, tenantId, provider => provider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(_ =>
            {
                provider.GetRequiredService<ApplicationDbContext>().AddRange(role,
                    RoleAssignment.Assign(memberId, role.Id, RoleScope.Organization, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(setup.IsSuccess);
        await AccountJourney.AuthorizeAsync(approver, "business", Ct, tenantId);
        var capture = await PrepareCaptureAsync(root, tenantId, ownerId,
            [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.RequestApproval) { RoleId = role.Id }])]);
        var saved = await AsCaptureScopeAsync(root, tenantId,
            services => services.GetRequiredService<IFormRecordService>().CaptureAsync(capture, Ct));
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        var recordId = saved.Value.RecordId;
        var opened = await DeliverAsync(root, tenantId,
            new ExecuteFormAction(tenantId, Assert.Single(await ActionsAsync(root, tenantId, recordId)).Id));
        Assert.True(opened.IsSuccess);
        var task = await InTenantAsync(root, tenantId, provider => provider.GetRequiredService<ApplicationDbContext>().Set<FormApprovalTask>()
            .AsNoTracking().SingleAsync(row => row.RecordId == recordId, Ct));

        // Usuarios desactiva a quien decide con el orden de siempre (cuenta y después miembro): la decisión que llega en el medio
        // espera ese commit y lee la membresía que dejó, en lugar de aprobar con la de antes.
        Task<HttpResponseMessage>? decision = null;
        var deactivated = await InTenantAsync(root, tenantId, provider => provider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(async ct =>
            {
                await provider.GetRequiredService<ILoginMethodRepository>().LockUserAsync(account.UserId, ct);
                var members = provider.GetRequiredService<IMemberRepository>();
                await members.LockAsync(memberId, ct);
                decision = DecideAsync();
                Assert.NotSame(decision, await Task.WhenAny(decision, Task.Delay(TimeSpan.FromSeconds(2), ct)));
                var member = await provider.GetRequiredService<ApplicationDbContext>().Members.SingleAsync(row => row.Id == memberId, ct);
                return member.Deactivate();
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(deactivated.IsSuccess);
        using (var waited = await decision!)
            Assert.Equal(HttpStatusCode.Forbidden, waited.StatusCode);
        using (var inactive = await DecideAsync())
            Assert.Equal(HttpStatusCode.Forbidden, inactive.StatusCode);
        Assert.Equal(FormApprovalState.Open, await InTenantAsync(root, tenantId, provider => provider.GetRequiredService<ApplicationDbContext>()
            .Set<FormApprovalTask>().Where(row => row.Id == task.Id).Select(row => row.State).SingleAsync(Ct)));

        async Task<HttpResponseMessage> DecideAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{FormsTestData.Forms}/{capture.DefinitionId:D}/records/{recordId:D}/decision")
            {
                Content = JsonContent.Create(new { decision = "Approve", version = task.Version }),
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            return await approver.SendAsync(request, Ct);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Approval_opens_once_and_rejects_with_the_sealed_requirements_even_when_the_form_is_deactivated(bool reasonRequired)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Aprobación sellada");
        using var http = client;
        var root = factory.Services;
        var roleId = await InTenantAsync(root, tenantId, provider => provider.GetRequiredService<ApplicationDbContext>().Set<Role>()
            .Where(role => role.IsSystemRole && role.Name == SystemRoles.TenantAdmin).Select(role => role.Id).SingleAsync(Ct));
        var capture = await PrepareCaptureAsync(root, tenantId, ownerId,
        [
            new(FormRuleEvent.Received, [],
            [
                new(FormRuleActionKind.RequestApproval) { RoleId = roleId, SubmitterMayDecide = true, RejectReasonRequired = reasonRequired },
            ]),
            new(FormRuleEvent.Rejected, [], [new(FormRuleActionKind.NotifySubmitter)]),
        ]);
        var stored = await AsCaptureScopeAsync(root, tenantId,
            services => services.GetRequiredService<IFormRecordService>().CaptureAsync(capture, Ct));
        Assert.True(stored.IsSuccess, stored.Error.Code);
        var recordId = stored.Value.RecordId;
        var action = Assert.Single(await ActionsAsync(root, tenantId, recordId));
        var delivery = new ExecuteFormAction(tenantId, action.Id);
        await Task.WhenAll(DeliverAsync(root, tenantId, delivery), DeliverAsync(root, tenantId, delivery));

        var task = await InTenantAsync(root, tenantId, provider => provider.GetRequiredService<ApplicationDbContext>().Set<FormApprovalTask>()
            .AsNoTracking().SingleAsync(row => row.RecordId == recordId, Ct));
        Assert.True(task.SubmitterMayDecide);
        Assert.Equal(reasonRequired, task.RejectReasonRequired);
        Assert.Equal(FormApprovalState.Open, task.State);
        Assert.Equal(roleId, task.RoleId);

        var deactivated = await InTenantAsync(root, tenantId, provider => provider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(async ct =>
            {
                var db = provider.GetRequiredService<ApplicationDbContext>();
                var state = await db.Set<FormDefinitionState>().SingleAsync(row => row.DefinitionId == capture.DefinitionId, ct);
                var nowUtc = root.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
                var revised = FormRuleSet.Seal(capture.DefinitionId, 2,
                [
                    new(FormRuleEvent.Received, [],
                    [
                        new(FormRuleActionKind.RequestApproval) { RoleId = roleId, SubmitterMayDecide = false, RejectReasonRequired = !reasonRequired },
                    ]),
                ], ownerId, nowUtc);
                db.Add(revised);
                state.ActivateRules(revised.Id);
                return state.Deactivate(ownerId, nowUtc);
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(deactivated.IsSuccess);

        if (reasonRequired)
        {
            using var missingReason = await DecideAsync(null);
            Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);
            var problem = await missingReason.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal("Forms.Approval.ReasonRequired", problem.GetProperty("code").GetString());
        }

        // El motivo llega limpio por el borde HTTP (textos-libres): sin espacios en los bordes ni invisibles.
        var reason = reasonRequired ? " \u200BFalta una firma  " : null;
        var decisions = await Task.WhenAll(DecideAsync(reason), DecideAsync(reason));
        using var success = Assert.Single(decisions, response => response.StatusCode == HttpStatusCode.OK);
        using var raced = Assert.Single(decisions, response => response.StatusCode == HttpStatusCode.Conflict);
        var body = await success.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Rejected", body.GetProperty("state").GetString());
        Assert.NotEqual(task.Version, body.GetProperty("version").GetUInt32());
        var conflict = await raced.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Forms.Approval.AlreadyDecided", conflict.GetProperty("code").GetString());
        Assert.Single(await ActionsAsync(root, tenantId, recordId), run => run.Event == FormRuleEvent.Rejected);
        Assert.Equal(reasonRequired ? "Falta una firma" : null, await InTenantAsync(root, tenantId, provider => provider
            .GetRequiredService<ApplicationDbContext>().Set<FormApprovalTask>().Where(row => row.Id == task.Id)
            .Select(row => row.Reason).SingleAsync(Ct)));

        async Task<HttpResponseMessage> DecideAsync(string? reason)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{FormsTestData.Forms}/{capture.DefinitionId:D}/records/{recordId:D}/decision")
            {
                Content = JsonContent.Create(new { decision = "Reject", reason, version = task.Version }),
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            return await http.SendAsync(request, Ct);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Capture_seals_its_rule_revision_and_redelivered_messages_confirm_each_effect_once_in_order(bool fromWeb)
    {
        var applied = new ConcurrentQueue<FormRuleActionKind>();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFormActionEffect>();
            AddEffect(services, FormRuleActionKind.BuildPdf, applied, FormActionOutcome.Done);
            AddEffect(services, FormRuleActionKind.NotifySubmitter, applied, FormActionOutcome.Done);
        }));
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Acciones durables");
        using var http = client;
        var capture = await PrepareCaptureAsync(host.Services, tenantId, ownerId);
        using var captureActivity = fromWeb ? null : new Activity("capture-form").SetIdFormat(ActivityIdFormat.W3C).Start();
        var recordId = fromWeb ? await SubmitFromWebAsync(http, capture) : await AsCaptureScopeAsync(host.Services, tenantId, async services =>
        {
            var service = services.GetRequiredService<IFormRecordService>();
            var first = await service.CaptureAsync(capture, Ct);
            var replay = await service.CaptureAsync(capture, Ct);
            Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Code : null);
            Assert.True(replay.IsSuccess, replay.IsFailure ? replay.Error.Code : null);
            Assert.Equal(first.Value.RecordId, replay.Value.RecordId);
            return first.Value.RecordId;
        });
        captureActivity?.Stop();
        var actions = await ActionsAsync(host.Services, tenantId, recordId);
        Assert.Equal(2, actions.Length);
        Assert.All(actions, action => Assert.NotEqual(Guid.Empty, action.RuleSetId));
        if (captureActivity is not null)
            Assert.All(actions, action => Assert.Equal(captureActivity.Id, action.TraceParent));

        var observedTraces = new ConcurrentQueue<ActivityTraceId>();
        using var traces = new ActivityListener
        {
            ShouldListenTo = source => source.Name == FormActionTracing.SourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => observedTraces.Enqueue(activity.TraceId),
        };
        ActivitySource.AddActivityListener(traces);

        await DeliverAsync(host.Services, tenantId, new ExecuteFormAction(tenantId, actions[1].Id));
        await DeliverAsync(host.Services, Guid.NewGuid(), new ExecuteFormAction(tenantId, actions[0].Id));
        Assert.Empty(applied);

        var firstAction = new ExecuteFormAction(tenantId, actions[0].Id);
        await Task.WhenAll(DeliverAsync(host.Services, tenantId, firstAction), DeliverAsync(host.Services, tenantId, firstAction));
        Assert.Equal([FormRuleActionKind.BuildPdf], applied.ToArray());

        await DeliverAsync(host.Services, tenantId, new ExecuteFormAction(tenantId, actions[1].Id));
        await DeliverAsync(host.Services, tenantId, firstAction);
        Assert.Equal([FormRuleActionKind.BuildPdf, FormRuleActionKind.NotifySubmitter], applied.ToArray());
        if (captureActivity is not null)
            Assert.Contains(captureActivity.TraceId, observedTraces);
        Assert.All(await ActionsAsync(host.Services, tenantId, recordId),
            action => Assert.Equal(FormActionExecutionState.Done, action.State));
    }

    [Fact]
    public async Task Uncertainty_waits_for_a_read_only_reconciliation_before_the_next_effect()
    {
        var applied = new ConcurrentQueue<FormRuleActionKind>();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFormActionEffect>();
            AddEffect(services, FormRuleActionKind.NotifySubmitter, applied, new(FormActionExecutionState.Uncertain));
            AddEffect(services, FormRuleActionKind.BuildPdf, applied, FormActionOutcome.Done);
        }));
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Acciones en duda");
        using var http = client;
        // Un aviso en duda (no un PDF: «Reintentar» en un PDF en duda lo vuelve a armar).
        var capture = await PrepareCaptureAsync(host.Services, tenantId, ownerId, [new(FormRuleEvent.Received, [],
            [new(FormRuleActionKind.NotifySubmitter) { Text = "Recibimos {number}" }, new(FormRuleActionKind.BuildPdf)])]);
        var result = await AsCaptureScopeAsync(host.Services, tenantId,
            services => services.GetRequiredService<IFormRecordService>().CaptureAsync(capture, Ct));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var actions = await ActionsAsync(host.Services, tenantId, result.Value.RecordId);

        await DeliverAsync(host.Services, tenantId, new ExecuteFormAction(tenantId, actions[0].Id));
        await DeliverAsync(host.Services, tenantId, new ExecuteFormAction(tenantId, actions[1].Id));
        Assert.Equal([FormRuleActionKind.NotifySubmitter], applied.ToArray());
        Assert.Equal(FormActionExecutionState.InProgress, (await ActionsAsync(host.Services, tenantId, result.Value.RecordId))[0].State);

        await InTenantAsync(host.Services, tenantId, async services =>
        {
            await services.GetRequiredService<IFormActionService>().GiveUpAsync(new ReconcileFormAction(tenantId, actions[0].Id), Ct);
            return true;
        });
        var uncertain = (await ActionsAsync(host.Services, tenantId, result.Value.RecordId))[0];
        Assert.Equal(FormActionExecutionState.Uncertain, uncertain.State);
        // «En duda» sigue frenando a la siguiente: no se sabe si su efecto quedó.
        await DeliverAsync(host.Services, tenantId, new ExecuteFormAction(tenantId, actions[1].Id));
        Assert.Equal([FormRuleActionKind.NotifySubmitter], applied.ToArray());
        await using (var discovery = host.Services.CreateAsyncScope())
        {
            using var scope = discovery.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            Assert.DoesNotContain(await discovery.ServiceProvider.GetRequiredService<IFormActionRepository>().ListReadyAsync(null,
                [FormRuleActionKind.NotifySubmitter, FormRuleActionKind.BuildPdf], 100, Ct), row => row.Id == actions[1].Id);
        }
        var path = $"{FormsTestData.Forms}/{capture.DefinitionId:D}/records/{result.Value.RecordId:D}/executions/{uncertain.Id:D}/retry";
        using var retry = await FormsTestData.PostIdempotentAsync(http, path, new { version = uncertain.Version });
        Assert.True(retry.IsSuccessStatusCode, await retry.Content.ReadAsStringAsync(Ct));
        using var stale = await FormsTestData.PostIdempotentAsync(http, path, new { version = uncertain.Version });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal([FormRuleActionKind.NotifySubmitter], applied.ToArray());

        var reconciled = await InTenantAsync(host.Services, tenantId,
            services => services.GetRequiredService<IFormActionService>().ConsumeAsync(new ReconcileFormAction(tenantId, actions[0].Id), Ct));
        Assert.True(reconciled.IsSuccess);
        await DeliverAsync(host.Services, tenantId, new ExecuteFormAction(tenantId, actions[1].Id));
        Assert.Equal([FormRuleActionKind.NotifySubmitter, FormRuleActionKind.BuildPdf], applied.ToArray());
    }

    [Fact]
    public async Task A_technical_failure_can_be_retried_and_runs_the_effect_once_more()
    {
        var applied = new ConcurrentQueue<FormRuleActionKind>();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFormActionEffect>();
            AddEffect(services, FormRuleActionKind.BuildPdf, applied, FormActionOutcome.Done);
            AddEffect(services, FormRuleActionKind.NotifySubmitter, applied, FormActionOutcome.Done);
        }));
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Acciones caídas");
        using var http = client;
        var capture = await PrepareCaptureAsync(host.Services, tenantId, ownerId);
        var result = await AsCaptureScopeAsync(host.Services, tenantId,
            services => services.GetRequiredService<IFormRecordService>().CaptureAsync(capture, Ct));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var recordId = result.Value.RecordId;
        var actions = await ActionsAsync(host.Services, tenantId, recordId);

        await InTenantAsync(host.Services, tenantId, async services =>
        {
            await services.GetRequiredService<IFormActionService>().GiveUpAsync(new ExecuteFormAction(tenantId, actions[0].Id), Ct);
            return true;
        });
        var failed = (await ActionsAsync(host.Services, tenantId, recordId))[0];
        Assert.Equal(FormActionExecutionState.Failed, failed.State);
        Assert.Equal("ExecutionFailed", failed.FailureCode);
        var path = $"{FormsTestData.Forms}/{capture.DefinitionId:D}/records/{recordId:D}";
        var workflow = await http.GetFromJsonAsync<JsonElement>($"{path}/workflow", Ct);
        var activity = Assert.Single(workflow.GetProperty("activity").EnumerateArray(), item =>
            item.TryGetProperty("executionId", out var id) && id.ValueKind == JsonValueKind.String && id.GetGuid() == failed.Id);
        Assert.True(activity.GetProperty("canRetry").GetBoolean());

        using var retry = await FormsTestData.PostIdempotentAsync(http, $"{path}/executions/{failed.Id:D}/retry",
            new { version = failed.Version });
        Assert.True(retry.IsSuccessStatusCode, await retry.Content.ReadAsStringAsync(Ct));
        Assert.Equal(FormActionExecutionState.Pending, (await ActionsAsync(host.Services, tenantId, recordId))[0].State);

        await DeliverAsync(host.Services, tenantId, new ExecuteFormAction(tenantId, actions[0].Id));
        Assert.Equal([FormRuleActionKind.BuildPdf], applied.ToArray());
        Assert.Equal(FormActionExecutionState.Done, (await ActionsAsync(host.Services, tenantId, recordId))[0].State);
    }

    [Fact]
    public async Task Role_recipients_include_only_active_members_and_exclude_the_submitter_when_deciding()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Destinatarios de reglas");
        using var http = client;
        var eligible = await InTenantAsync(factory.Services, tenantId, async services =>
        {
            var roles = services.GetRequiredService<IRoleReader>();
            var role = Assert.Single(await roles.ListOrganizationRoleIdsAsync(ownerId, Ct));
            var notices = services.GetRequiredService<IMemberNoticeReader>();
            var member = Assert.Single(await notices.ListNoticeRecipientsAsync([ownerId, Guid.NewGuid()], Ct));
            Assert.Equal(ownerId, member.UserId);
            Assert.NotNull(member.VerifiedEmail);
            Assert.Equal(ownerId, Assert.Single(await notices.ListRoleNoticeRecipientsAsync(role, null, 10, Ct)).UserId);
            Assert.Empty(await notices.ListRoleNoticeRecipientsAsync(role, ownerId, 10, Ct));
            Assert.False(await notices.HasActiveRoleHolderWithPermissionAsync(role, Permissions.Forms.ApprovalsDecide, [ownerId], Ct));
            return await notices.HasActiveRoleHolderWithPermissionAsync(role, Permissions.Forms.ApprovalsDecide, [], Ct);
        });
        Assert.True(eligible);
    }

    [Fact]
    public async Task Disabled_module_preserves_a_pending_action_and_excludes_it_from_rescue_discovery()
    {
        var applied = new ConcurrentQueue<FormRuleActionKind>();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFormActionEffect>();
            AddEffect(services, FormRuleActionKind.BuildPdf, applied, FormActionOutcome.Done);
        }));
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Reglas pausadas");
        using var http = client;
        var capture = await PrepareCaptureAsync(host.Services, tenantId, ownerId);
        var result = await AsCaptureScopeAsync(host.Services, tenantId,
            services => services.GetRequiredService<IFormRecordService>().CaptureAsync(capture, Ct));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var actions = await ActionsAsync(host.Services, tenantId, result.Value.RecordId);

        await FormPublicationExecutionTests.SetFormsEnabledAsync(host.Services, tenantId, enabled: false);
        await DeliverAsync(host.Services, tenantId, new ExecuteFormAction(tenantId, actions[0].Id));
        Assert.Empty(applied);
        Assert.All(await ActionsAsync(host.Services, tenantId, result.Value.RecordId),
            action => Assert.Equal(FormActionExecutionState.Pending, action.State));
        await using (var discovery = host.Services.CreateAsyncScope())
        {
            var repository = discovery.ServiceProvider.GetRequiredService<IFormActionRepository>();
            var now = discovery.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var cutoffUtc = now.AddMinutes(1);
            Assert.DoesNotContain(tenantId, await repository.ListOrganizationsWithReadyActionsAsync(cutoffUtc,
                now, [FormRuleActionKind.BuildPdf], 100, Ct));
            await FormPublicationExecutionTests.SetFormsEnabledAsync(host.Services, tenantId, enabled: true);
            Assert.Contains(tenantId, await repository.ListOrganizationsWithReadyActionsAsync(cutoffUtc,
                now, [FormRuleActionKind.BuildPdf], 100, Ct));
        }

        await DeliverAsync(host.Services, tenantId, new ExecuteFormAction(tenantId, actions[0].Id));
        Assert.Equal([FormRuleActionKind.BuildPdf], applied.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Recipient_retry_requires_whatsapp_review_and_preserves_the_completed_execution(bool observeReview)
    {
        var channel = new ProbeRecipientChannel();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFormActionRecipientRetryChannel>();
            services.AddSingleton<IFormActionRecipientRetryChannel>(channel);
            services.AddSingleton<IStructuredRecordActionChannel>(new ProbeRecipientDeliveryChannel(channel));
        }));
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Reintento de aviso");
        using var http = client;
        using var retrier = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var retryActor = await AccountJourney.RegisterAsync(host, retrier, Ct);
        var retryMember = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, retryActor.UserId, Ct);
        await FormsTestData.GrantAsync(factory, tenantId, retryMember, Permissions.Forms.RulesManage, Permissions.Forms.RecordsRead);
        await AccountJourney.AuthorizeAsync(retrier, "business", Ct, tenantId);
        var capture = await PrepareCaptureAsync(host.Services, tenantId, ownerId);
        var captured = await AsCaptureScopeAsync(host.Services, tenantId,
            services => services.GetRequiredService<IFormRecordService>().CaptureAsync(capture, Ct));
        Assert.True(captured.IsSuccess, captured.IsFailure ? captured.Error.Code : null);
        var actions = await ActionsAsync(host.Services, tenantId, captured.Value.RecordId);
        var recipient = FormActionRecipient.Create(actions[1].Id, FormActionRecipientKind.Member, FormActionRecipientChannel.WhatsApp,
            ownerId, contactId: null);
        recipient.SetOutboxMessage(channel.MessageId);
        await InTenantAsync(host.Services, tenantId, provider => provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var action = await provider.GetRequiredService<IFormActionRepository>().LockAsync(actions[1].Id, ct);
            action!.Complete();
            provider.GetRequiredService<ApplicationDbContext>().Add(recipient);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));

        var path = $"{FormsTestData.Forms}/{capture.DefinitionId:D}/records/{captured.Value.RecordId:D}";
        var actionPath = $"{path}/executions/{actions[1].Id:D}/recipients/{recipient.Id:D}/retry";
        var pending = await ReadRecipientAsync();
        Assert.Equal("Unconfirmed", pending.GetProperty("state").GetString());
        Assert.False(pending.GetProperty("canRetry").GetBoolean());
        var version = recipient.Version;
        using (var tooSoon = await FormsTestData.PostIdempotentAsync(http, actionPath, new { version }))
            Assert.Equal(HttpStatusCode.Conflict, tooSoon.StatusCode);

        channel.ReviewedBy = ownerId;
        channel.ReviewedAtUtc = DateTime.UnixEpoch;
        if (observeReview)
        {
            await InTenantAsync(host.Services, tenantId, provider => provider.GetRequiredService<IUnitOfWork>()
                .ExecuteInTransactionAsync(async ct =>
                {
                    var observer = provider.GetRequiredService<IStructuredActionSettlementObserver>();
                    var review = new StructuredActionState(channel.MessageId, StructuredActionDeliveryState.Unconfirmed,
                        null, ownerId, channel.ReviewedAtUtc);
                    await observer.ObserveAsync(review, ct);
                    await observer.ObserveAsync(review, ct);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct));
        }
        var reviewed = await ReadRecipientAsync();
        version = reviewed.GetProperty("version").GetUInt32();
        Assert.True(reviewed.GetProperty("canRetry").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(reviewed.GetProperty("review").GetProperty("by").GetString()));
        using var retried = await FormsTestData.PostIdempotentAsync(retrier, actionPath, new { version });
        Assert.True(retried.IsSuccessStatusCode, await retried.Content.ReadAsStringAsync(Ct));
        var retryVersion = (await retried.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("version").GetUInt32();
        Assert.NotEqual(version, retryVersion);
        Assert.Equal(1, channel.RetryCount);
        var current = (await ActionsAsync(host.Services, tenantId, captured.Value.RecordId))[1];
        Assert.Equal(FormActionExecutionState.Done, current.State);
        Assert.Equal(FormExecutionLastRequestKind.RetryRecipient, current.LastRequestKind);
        var retryAtUtc = Assert.IsType<DateTime>(current.LastRequestedAtUtc);
        Assert.False((await ReadRecipientAsync()).TryGetProperty("review", out var obsoleteReview) && obsoleteReview.ValueKind != JsonValueKind.Null);
        var after = await http.GetFromJsonAsync<JsonElement>($"{path}/workflow", Ct);
        var history = after.GetProperty("deliveryHistory");
        var events = history.GetProperty("items").EnumerateArray().ToArray();
        Assert.Collection(events,
            retry => AssertEvent(retry, "RetryRecipient", retryAtUtc),
            review => AssertEvent(review, "Review", channel.ReviewedAtUtc.Value));
        var actors = await InTenantAsync(host.Services, tenantId, provider => provider.GetRequiredService<ApplicationDbContext>()
            .Set<FormActionDeliveryEvent>().AsNoTracking().Where(row => row.RecordId == captured.Value.RecordId)
            .ToDictionaryAsync(row => row.Kind, row => row.ActorUserId, Ct));
        Assert.Equal(retryActor.UserId, actors[FormActionDeliveryEventKind.RetryRecipient]);
        Assert.Equal(ownerId, actors[FormActionDeliveryEventKind.Review]);

        var firstPage = (await http.GetFromJsonAsync<JsonElement>($"{path}/workflow?deliveryLimit=1", Ct)).GetProperty("deliveryHistory");
        Assert.True(firstPage.GetProperty("hasMore").GetBoolean());
        Assert.Equal(events[0].GetProperty("id").GetGuid(), Assert.Single(firstPage.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        var next = firstPage.GetProperty("nextCursor").GetString();
        var nextPage = (await http.GetFromJsonAsync<JsonElement>($"{path}/workflow?deliveryLimit=1&deliveryAfter={next}", Ct)).GetProperty("deliveryHistory");
        Assert.False(nextPage.GetProperty("hasMore").GetBoolean());
        Assert.Equal(events[1].GetProperty("id").GetGuid(), Assert.Single(nextPage.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        using var invalidCursor = await http.GetAsync($"{path}/workflow?deliveryAfter=xx", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalidCursor.StatusCode);

        var (foreignClient, foreignTenant, _) = await FormsTestData.BusinessAsync(factory, host, "Otro historial");
        using var foreign = foreignClient;
        using var denied = await foreign.GetAsync($"{path}/workflow?deliveryAfter={next}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        var foreignRows = await InTenantAsync(host.Services, foreignTenant, provider => provider.GetRequiredService<ApplicationDbContext>()
            .Database.SqlQuery<int>($"""SELECT count(*)::integer AS "Value" FROM tenant."FormActionDeliveryEvents" WHERE "RecordId" = {captured.Value.RecordId}""")
            .SingleAsync(Ct));
        Assert.Equal(0, foreignRows);

        var legacyRequestUtc = DateTime.UnixEpoch.AddDays(2);
        if (observeReview)
        {
            // Una réplica con la versión anterior registra solamente el último pedido en la ejecución.
            await InTenantAsync(host.Services, tenantId, provider => provider.GetRequiredService<IUnitOfWork>()
                .ExecuteInTransactionAsync(async ct =>
                {
                    var previous = await provider.GetRequiredService<IFormActionRepository>().LockAsync(current.Id, ct);
                    Assert.NotNull(previous);
                    previous.RecordRecipientRetry(ownerId, legacyRequestUtc);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct));
        }
        channel.ReviewedAtUtc = DateTime.UnixEpoch.AddDays(3);
        channel.ReviewedBy = retryActor.UserId;
        using var retriedAgain = await FormsTestData.PostIdempotentAsync(http, actionPath, new { version = retryVersion });
        Assert.True(retriedAgain.IsSuccessStatusCode, await retriedAgain.Content.ReadAsStringAsync(Ct));
        var finalHistory = (await http.GetFromJsonAsync<JsonElement>($"{path}/workflow", Ct)).GetProperty("deliveryHistory");
        var finalEvents = finalHistory.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(observeReview ? 5 : 4, finalEvents.Length);
        Assert.Single(finalEvents, item => item.GetProperty("atUtc").GetDateTime() == retryAtUtc);
        if (observeReview)
            Assert.Equal("RetryRecipient", Assert.Single(finalEvents, item => item.GetProperty("atUtc").GetDateTime() == legacyRequestUtc)
                .GetProperty("kind").GetString());

        void AssertEvent(JsonElement item, string kind, DateTime atUtc)
        {
            Assert.Equal(kind, item.GetProperty("kind").GetString());
            Assert.Equal(actions[1].Id, item.GetProperty("executionId").GetGuid());
            Assert.Equal(recipient.Id, item.GetProperty("recipientId").GetGuid());
            Assert.Equal(atUtc, item.GetProperty("atUtc").GetDateTime());
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("by").GetString()));
        }

        async Task<JsonElement> ReadRecipientAsync()
        {
            var workflow = await http.GetFromJsonAsync<JsonElement>($"{path}/workflow", Ct);
            var notice = Assert.Single(workflow.GetProperty("activity").EnumerateArray(), item =>
                item.GetProperty("executionId").GetGuid() == actions[1].Id);
            return Assert.Single(notice.GetProperty("recipients").EnumerateArray());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stalled_rule_marks_its_notice_once_and_sends_only_inside_the_chat_window(bool openWindow)
    {
        var effects = new ConcurrentQueue<FormRuleActionKind>();
        var notices = new ConcurrentQueue<StructuredActionMessage>();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFormActionEffect>();
            AddEffect(services, FormRuleActionKind.BuildPdf, effects, new(FormActionExecutionState.Failed, "ExecutionFailed"));
            AddEffect(services, FormRuleActionKind.NotifySubmitter, effects, FormActionOutcome.Done);
            services.AddScoped<IStructuredRecordActionChannel>(provider => new ProbeNoticeChannel(notices, openWindow,
                provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<ApplicationDbContext>()));
        }));
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Aviso sin respuestas");
        using var http = client;
        var capture = await PrepareCaptureAsync(host.Services, tenantId, ownerId);
        var saved = await AsCaptureScopeAsync(host.Services, tenantId,
            services => services.GetRequiredService<IFormRecordService>().CaptureAsync(capture, Ct));
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        var actions = await ActionsAsync(host.Services, tenantId, saved.Value.RecordId);
        await DeliverAsync(host.Services, tenantId, new ExecuteFormAction(tenantId, actions[0].Id));
        await DeliverAsync(host.Services, tenantId, new ExecuteFormAction(tenantId, actions[1].Id));
        Assert.Equal([FormRuleActionKind.BuildPdf, FormRuleActionKind.NotifySubmitter], effects.ToArray());

        var signal = new NotifyStalledFormAction(tenantId, actions[0].Id);
        await Task.WhenAll(NotifyAsync(), NotifyAsync());
        var stalled = (await ActionsAsync(host.Services, tenantId, saved.Value.RecordId))[0];
        Assert.True(stalled.Unresolved);
        Assert.NotNull(stalled.StallNoticedAtUtc);
        if (!openWindow)
        {
            Assert.Empty(notices);
            return;
        }

        var notice = Assert.Single(notices);
        Assert.Equal(StructuredRecipient.Member(ownerId), notice.Recipient);
        Assert.Contains("VIS-", notice.Text, StringComparison.Ordinal);
        Assert.Contains("Visita", notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Ana", notice.Text, StringComparison.Ordinal);

        Task<Result> NotifyAsync() => InTenantAsync(host.Services, tenantId,
            services => services.GetRequiredService<IFormActionStallService>().ConsumeAsync(signal, Ct));
    }

    private static void AddEffect(IServiceCollection services, FormRuleActionKind kind, ConcurrentQueue<FormRuleActionKind> applied,
        FormActionOutcome outcome) =>
        services.AddScoped<IFormActionEffect>(provider => new ProbeEffect(kind, applied, outcome, provider.GetRequiredService<ApplicationDbContext>()));

    private static Task<Result> DeliverAsync(IServiceProvider services, Guid tenantId, ExecuteFormAction message) =>
        InTenantAsync(services, tenantId, provider => provider.GetRequiredService<IFormActionService>().ConsumeAsync(message, Ct));

    private static async Task<Guid> SubmitFromWebAsync(HttpClient client, StructuredRecordCapture capture)
    {
        var idempotencyKey = Guid.NewGuid().ToString("D");
        var answers = JsonSerializer.Serialize(capture.Values.Select(value => new { fieldId = value.FieldId, value = value.Text }));
        var first = await SubmitAsync();
        Assert.Equal(first, await SubmitAsync());
        return first;

        async Task<Guid> SubmitAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{FormsTestData.Forms}/{capture.DefinitionId:D}/records");
            request.Headers.Add("Idempotency-Key", idempotencyKey);
            request.Content = new MultipartFormDataContent
            {
                { new StringContent(capture.VersionId.ToString("D")), "versionId" },
                { new StringContent(answers), "answers" },
            };
            using var response = await client.SendAsync(request, Ct);
            Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
            return Assert.IsType<FormEntrySubmittedResponse>(await response.Content.ReadFromJsonAsync<FormEntrySubmittedResponse>(Ct)).RecordId;
        }
    }

    [Fact]
    public async Task Delivery_history_migration_reverts_only_while_empty_and_preserves_forced_rls()
    {
        const string previous = "20261212142201_WhatsAppFormNoticeIndexes";
        const string current = "20261212142202_FormActionDeliveryEvents";
        const string table = "tenant.\"FormActionDeliveryEvents\"";
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync(previous, Ct);
        Assert.False(await db.Database.SqlQuery<bool>($"""
            SELECT to_regclass({table}) IS NOT NULL AS "Value"
            """).SingleAsync(Ct));
        await migrator.MigrateAsync(current, Ct);
        await migrator.MigrateAsync(cancellationToken: Ct);

        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(isolated, "Reversión de historial");
        using var http = client;
        var capture = await PrepareCaptureAsync(isolated.Services, tenantId, ownerId);
        var saved = await AsCaptureScopeAsync(isolated.Services, tenantId,
            services => services.GetRequiredService<IFormRecordService>().CaptureAsync(capture, Ct));
        Assert.True(saved.IsSuccess);
        var execution = (await ActionsAsync(isolated.Services, tenantId, saved.Value.RecordId))[0];
        var entry = FormActionDeliveryEvent.Retry(execution, recipientId: null, FormExecutionLastRequestKind.Retry,
            ownerId, capture.SubmittedAtUtc);
        var recorded = await InTenantAsync(isolated.Services, tenantId, provider => provider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(_ =>
            {
                provider.GetRequiredService<IFormActionDeliveryEventRepository>().Add(entry);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(recorded.IsSuccess);

        await migrator.MigrateAsync(current, Ct);
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refusal.SqlState);
        Assert.Equal("FormActionDeliveryEvents cannot be reverted with saved delivery history", refusal.MessageText);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(Ct));
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT relforcerowsecurity AS "Value" FROM pg_class WHERE oid = to_regclass({table})
            """).SingleAsync(Ct));
        Assert.True(await InTenantAsync(isolated.Services, tenantId, provider => provider.GetRequiredService<ApplicationDbContext>()
            .Set<FormActionDeliveryEvent>().AnyAsync(row => row.Id == entry.Id, Ct)));
    }

    private static Task<FormActionExecution[]> ActionsAsync(IServiceProvider services, Guid tenantId, Guid recordId) =>
        InTenantAsync(services, tenantId, provider => provider.GetRequiredService<ApplicationDbContext>().Set<FormActionExecution>()
            .AsNoTracking().Where(action => action.RecordId == recordId).OrderBy(action => action.Position).ToArrayAsync(Ct));

    private static async Task<StructuredRecordCapture> PrepareCaptureAsync(IServiceProvider services, Guid tenantId, Guid ownerId,
        IReadOnlyList<FormRule>? rules = null)
    {
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var question = new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Cliente", null, false, 80,
            null, null, null, null, null, []);
        var definition = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar", [question], []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        var version = FormVersion.Seal(definition, 1, ownerId, nowUtc).Value;
        var questionId = version.ReadQuestions()[0].FieldId;
        var revision = FormRuleSet.Seal(definition.Id, 1,
            rules ?? [new(FormRuleEvent.Received, [new(questionId, FormConditionOperators.EqualTo, ["ÁNA"])],
                [new(FormRuleActionKind.BuildPdf), new(FormRuleActionKind.NotifySubmitter)])],
            ownerId, nowUtc);
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, nowUtc);
        state.LockPrefix(nowUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);
        state.ActivateRules(revision.Id);
        var saved = await InTenantAsync(services, tenantId, provider => provider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(_ =>
            {
                provider.GetRequiredService<ApplicationDbContext>().AddRange(definition, state, version, revision, publication);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return new StructuredRecordCapture($"whatsapp:{Guid.NewGuid():N}", definition.Id, version.Id,
            StructuredRecipient.Member(ownerId), nowUtc, [new(questionId, Text: "Ana")], "es-AR");
    }

    private static async Task<T> InTenantAsync<T>(IServiceProvider root, Guid tenantId, Func<IServiceProvider, Task<T>> run)
    {
        await using var scope = root.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await run(scope.ServiceProvider);
    }

    private static async Task<T> AsCaptureScopeAsync<T>(IServiceProvider root, Guid tenantId, Func<IServiceProvider, Task<T>> run)
    {
        await using var scope = root.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        return await run(scope.ServiceProvider);
    }

    private sealed class ProbeEffect(FormRuleActionKind kind, ConcurrentQueue<FormRuleActionKind> applied,
        FormActionOutcome outcome, ApplicationDbContext db) : IFormActionEffect
    {
        public FormRuleActionKind Kind => kind;

        public Task<IFormPreparedAction> PrepareAsync(FormActionContext context, CancellationToken ct)
        {
            Assert.Null(db.Database.CurrentTransaction);
            return Task.FromResult<IFormPreparedAction>(new ProbePreparation(db, outcome, () => applied.Enqueue(kind)));
        }

        public Task<IFormPreparedAction> ReconcileAsync(FormActionContext context, CancellationToken ct)
        {
            Assert.Null(db.Database.CurrentTransaction);
            return Task.FromResult<IFormPreparedAction>(new ProbePreparation(db, FormActionOutcome.Done, () => { }));
        }
    }

    private sealed class ProbePreparation(ApplicationDbContext db, FormActionOutcome outcome, Action apply) : IFormPreparedAction
    {
        public Task<FormActionOutcome> ApplyAsync(FormRecord record, FormActionExecution execution, CancellationToken ct)
        {
            Assert.NotNull(db.Database.CurrentTransaction);
            apply();
            return Task.FromResult(outcome);
        }
    }

    private sealed class ProbeRecipientChannel : IFormActionRecipientRetryChannel
    {
        public FormActionRecipientChannel Channel => FormActionRecipientChannel.WhatsApp;
        public Guid MessageId { get; } = Guid.NewGuid();
        public Guid? ReviewedBy { get; set; }
        public DateTime? ReviewedAtUtc { get; set; }
        public int RetryCount { get; private set; }

        public Task<FormActionRecipientDeliveryRow> ReadDeliveryAsync(FormActionRecipient recipient, CancellationToken ct) =>
            Task.FromResult(new FormActionRecipientDeliveryRow(FormActionRecipientState.Unconfirmed, null, ReviewedAtUtc, ReviewedBy));

        public Task<Result<Guid>> EnqueueRetryAsync(FormActionContext context, FormActionRecipient recipient, CancellationToken ct)
        {
            RetryCount++;
            return Task.FromResult(Result.Success(Guid.NewGuid()));
        }
    }

    private sealed class ProbeRecipientDeliveryChannel(ProbeRecipientChannel retry) : IStructuredRecordActionChannel
    {
        public Task<StructuredActionReach> GetReachAsync(StructuredRecipient recipient, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<Result<StructuredActionReceipt>> SendAsync(StructuredActionMessage message, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PagedResult<StructuredActionTemplate>> ListTemplatesAsync(PagedRequest page, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StructuredActionTemplate>> ListTemplatesByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StructuredActionState>> ReadStatesAsync(IReadOnlyCollection<Guid> keys, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<StructuredActionState>>(keys.Contains(retry.MessageId)
                ? [new StructuredActionState(retry.MessageId, StructuredActionDeliveryState.Unconfirmed, null, retry.ReviewedBy, retry.ReviewedAtUtc)]
                : []);
    }

    private sealed class ProbeNoticeChannel(ConcurrentQueue<StructuredActionMessage> notices, bool openWindow,
        TimeProvider clock, ApplicationDbContext db) : IStructuredRecordActionChannel
    {
        public Task<StructuredActionReach> GetReachAsync(StructuredRecipient recipient, CancellationToken ct)
        {
            Assert.Null(db.Database.CurrentTransaction);
            var until = clock.GetUtcNow().UtcDateTime.AddMinutes(openWindow ? 1 : -1);
            return Task.FromResult(new StructuredActionReach(true, until));
        }

        public Task<Result<StructuredActionReceipt>> SendAsync(StructuredActionMessage message, CancellationToken ct)
        {
            Assert.NotNull(db.Database.CurrentTransaction);
            notices.Enqueue(message);
            return Task.FromResult(Result.Success(new StructuredActionReceipt(message.Key)));
        }

        public Task<PagedResult<StructuredActionTemplate>> ListTemplatesAsync(PagedRequest page, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<StructuredActionTemplate>> ListTemplatesByIdsAsync(IReadOnlyCollection<Guid> ids,
            CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<StructuredActionState>> ReadStatesAsync(IReadOnlyCollection<Guid> keys, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
