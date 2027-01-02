using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>Responder, confirmar, sumarse y borrar: la propuesta no escribe y la ruta de siempre guarda una sola vez.</summary>
public sealed partial class AssistantActionContractTests
{
    private const string HelpdeskReply = "helpdesk.reply@1";
    private const string HelpdeskConfirm = "helpdesk.confirm@1";
    private const string HelpdeskJoin = "helpdesk.join@1";
    private const string HelpdeskRemove = "helpdesk.remove@1";
    private const string Threads = "/api/organization/helpdesk/requests/";

    [Fact]
    public async Task Helpdesk_reply_is_sent_once_to_the_request_that_was_shown()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = NewHelpdeskClient(host);
        var (tenant, owner, actor) = await HelpdeskStageAsync(host, client);
        var (id, _) = await SeedThreadAsync(host, tenant, owner, "La planilla sale vacía", HelpdeskVisibility.Shared);
        await SeedThreadAsync(host, tenant, owner, "El PDF sale cortado en abril", HelpdeskVisibility.Private);
        await SeedThreadAsync(host, tenant, owner, "El PDF sale cortado en mayo", HelpdeskVisibility.Private);

        var text = new { field = "text", value = (object)"También pasa con el PDF" };
        foreach (var named in new[] { "la planilla", id.ToString("D"), "La planilla sale vacía" })
        {
            var accepted = await ProposeThreadAsync(host, actor, HelpdeskReply, null, [new { field = "request", value = (object)named }, text]);
            Assert.Equal((AssistantActionToolData.Accepted, false), (accepted.Outcome, accepted.Resolution!.NeedsScreen));
        }
        // Con dos parecidos pregunta. Un texto largo y un pedido ajeno no llegan al botón.
        Assert.Contains(HelpdeskRequestErrors.AmbiguousCode, Errors(await ProposeThreadAsync(host, actor, HelpdeskReply, null,
            [new { field = "request", value = (object)"PDF" }, text])), StringComparison.Ordinal);
        Assert.Contains(HelpdeskRequestErrors.NotFoundCode, Errors(await ProposeThreadAsync(host, actor, HelpdeskReply, null,
            [new { field = "request", value = (object)Guid.NewGuid().ToString("D") }, text])), StringComparison.Ordinal);
        Assert.NotEqual(AssistantActionToolData.Accepted, (await ProposeThreadAsync(host, actor, HelpdeskReply, null,
            [new { field = "request", value = (object)"la planilla" }, new { field = "text", value = (object)"  " }])).Outcome);
        Assert.True((await ProposeThreadAsync(host, actor, HelpdeskReply, null, [new { field = "request", value = (object)"la planilla" },
            new { field = "text", value = (object)new string('x', AssistantActionLimits.TextLength + 1) }])).Resolution!.NeedsScreen);

        var shown = await ProposeThreadAsync(host, actor, HelpdeskReply, null, [new { field = "request", value = (object)"la planilla" }, text]);
        var path = await ThreadCardAsync(tenant, owner, shown);
        using (var card = await ReadAsync(client, path))
        {
            Assert.Equal("chat", card.RootElement.GetProperty("confirmIn").GetString());
            Assert.Contains("La planilla sale vacía", card.RootElement.GetProperty("values")[0].GetProperty("label").GetString(), StringComparison.Ordinal);
        }
        Assert.Equal(0, await MessagesAsync(host, tenant, id));
        var key = await AttemptAsync(client, path);
        Assert.Equal(key, await AttemptAsync(client, path));
        Assert.Equal(HttpStatusCode.Accepted, await PostThreadAsync(client, id, "replies", key, new { text = "También pasa con el PDF" }));
        Assert.Equal(HttpStatusCode.Accepted, await PostThreadAsync(client, id, "replies", key, new { text = "También pasa con el PDF" }));
        await AssertStateAsync(client, path, "applied", null);
        using var again = await client.PostAsJsonAsync(path + "/attempts", new { }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(1, await MessagesAsync(host, tenant, id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Helpdesk_confirmation_belongs_to_the_resolution_that_was_shown(bool fixedIssue)
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = NewHelpdeskClient(host);
        var (tenant, owner, actor) = await HelpdeskStageAsync(host, client);
        var (open, _) = await SeedThreadAsync(host, tenant, owner, "El formulario no abre", HelpdeskVisibility.Shared);
        var (id, first) = await SeedThreadAsync(host, tenant, owner, "La planilla sale vacía", HelpdeskVisibility.Shared, resolved: true);

        Task<AssistantActionToolData> Propose(object request, string? text = "Sigue sin los totales") => ProposeThreadAsync(host, actor, HelpdeskConfirm, null,
            [new { field = "request", value = request }, new { field = "fixed", value = (object)fixedIssue }, .. text is null ? Array.Empty<object>() : [new { field = "text", value = (object)text }]]);
        Assert.Contains(HelpdeskRequestErrors.NotAllowedCode, Errors(await Propose(open.ToString("D"))), StringComparison.Ordinal);
        // «Se arregló» no lleva texto. «Sigue pasando» lo exige.
        Assert.Equal(fixedIssue, (await Propose("la planilla", null)).Outcome == AssistantActionToolData.Accepted);
        var accepted = await Propose("la planilla");
        Assert.Equal((AssistantActionToolData.Accepted, false), (accepted.Outcome, accepted.Resolution!.NeedsScreen));
        Assert.Equal(!fixedIssue, accepted.Resolution.Values.Any(value => value.Field == "text"));
        var stale = await ThreadCardAsync(tenant, owner, accepted);
        var second = await ReopenAndResolveAsync(host, tenant, id);
        Assert.NotEqual(first, second);
        await AssertStateAsync(client, stale, "unavailable", "version");

        var path = await ThreadCardAsync(tenant, owner, await Propose("la planilla"));
        var key = await AttemptAsync(client, path);
        object body = fixedIssue ? new { @fixed = true, resolution = second } : new { @fixed = false, resolution = second, text = "Sigue sin los totales" };
        Assert.Equal(HttpStatusCode.Accepted, await PostThreadAsync(client, id, "confirmation", key, body));
        Assert.Equal(HttpStatusCode.Accepted, await PostThreadAsync(client, id, "confirmation", key, body));
        await AssertStateAsync(client, path, "applied", null);
        Assert.Equal(1, await MessagesAsync(host, tenant, id));
        Assert.NotEqual(AssistantActionToolData.Accepted, (await Propose("la planilla")).Outcome);
    }

    [Fact]
    public async Task Helpdesk_join_only_finds_what_a_coworker_shared_and_needs_the_version_that_was_shown()
    {
        using var host = factory.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.UseSetting("Helpdesk:JoinWritesEnabled", "true");
        });
        using var client = NewHelpdeskClient(host);
        using var member = NewHelpdeskClient(host);
        var ticket = await new HelpdeskJoinTests(factory).PrepareAsync(host, client, member);
        await AssistantTestData.EnableAsync(factory, ticket.Tenant);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/organization/assistant/notice");
        var actor = await AssistantExecutionActorTests.CaptureAsync(client);
        var (id, _) = await SeedThreadAsync(host, ticket.Tenant, ticket.Member.UserId, "Falla al guardar cobros", HelpdeskVisibility.Shared);
        await SeedThreadAsync(host, ticket.Tenant, ticket.Member.UserId, "Liquidación reservada", HelpdeskVisibility.Private);
        Task<AssistantActionToolData> Propose(string request) => ProposeThreadAsync(host, actor, HelpdeskJoin, null,
            [new { field = "request", value = (object)request }, new { field = "text", value = (object)"También me pasa" }]);

        // El privado de otra persona no se ofrece por su título, ni siquiera a quien puede leer todos. El propio tampoco, y uno que
        // solo se le parece no se elige solo.
        Assert.Contains(HelpdeskRequestErrors.NotFoundCode, Errors(await Propose("Liquidación reservada")), StringComparison.Ordinal);
        Assert.Contains(HelpdeskRequestErrors.AmbiguousCode, Errors(await Propose("Falla de guardado")), StringComparison.Ordinal);
        var stale = await ThreadCardAsync(ticket.Tenant, actor.OwnerUserId, await Propose("cobros"));
        await TakeAsync(host, ticket.Tenant, id);
        await AssertStateAsync(client, stale, "unavailable", "version");

        var path = await ThreadCardAsync(ticket.Tenant, actor.OwnerUserId, await Propose("cobros"));
        var version = (await client.GetFromJsonAsync<JsonElement>(Threads + id, Ct)).GetProperty("version").GetUInt32();
        var key = await AttemptAsync(client, path);
        for (var tap = 0; tap < 2; tap++)
            Assert.Equal(HttpStatusCode.Accepted, await PostThreadAsync(client, id, "joins", key, new { version, text = "También me pasa" }));
        await AssertStateAsync(client, path, "applied", null);
        Assert.Equal(1, await MessagesAsync(host, ticket.Tenant, id));
        Assert.NotEqual(AssistantActionToolData.Accepted, (await Propose("cobros")).Outcome);

        var (other, _) = await SeedThreadAsync(host, ticket.Tenant, ticket.Member.UserId, "Otra falla", HelpdeskVisibility.Shared);
        using var closed = HelpdeskTestHost.Installed(factory);
        Assert.NotEqual(AssistantActionToolData.Accepted, (await ProposeThreadAsync(closed, actor, HelpdeskJoin, null,
            [new { field = "request", value = (object)other.ToString("D") }])).Outcome);
    }

    [Fact]
    public async Task Helpdesk_removal_only_opens_the_screen_and_is_applied_when_the_request_is_gone()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = NewHelpdeskClient(host);
        var (tenant, owner, actor) = await HelpdeskStageAsync(host, client);
        var (open, _) = await SeedThreadAsync(host, tenant, owner, "El formulario no abre", HelpdeskVisibility.Shared);
        var (id, _) = await SeedThreadAsync(host, tenant, owner, "La planilla sale vacía", HelpdeskVisibility.Private, resolved: true);

        Assert.Contains(HelpdeskRequestErrors.NotAllowedCode, Errors(await ProposeThreadAsync(host, actor, HelpdeskRemove, open.ToString("D"), [])), StringComparison.Ordinal);
        var accepted = await ProposeThreadAsync(host, actor, HelpdeskRemove, "la planilla", []);
        Assert.Equal((AssistantActionToolData.Accepted, id, true), (accepted.Outcome, accepted.Resolution!.TargetId!.Value, accepted.Resolution.NeedsScreen));
        var path = await ThreadCardAsync(tenant, owner, accepted);
        using var card = await ReadAsync(client, path);
        Assert.Equal("screen", card.RootElement.GetProperty("confirmIn").GetString());
        Assert.False(string.IsNullOrWhiteSpace(card.RootElement.GetProperty("target").GetProperty("detail").GetString()));
        var version = card.RootElement.GetProperty("target").GetProperty("version").GetUInt32();

        // Decir que se borró no alcanza: el pedido tiene que faltar.
        using (var early = await client.PostAsJsonAsync(path + "/applied", new { }, Ct)) Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        using (var stale = await client.DeleteAsync($"{Threads}{id}?version={version + 1}", Ct)) Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using (var deleted = await client.DeleteAsync($"{Threads}{id}?version={version}", Ct)) Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using (var applied = await client.PostAsJsonAsync(path + "/applied", new { }, Ct)) Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        await AssertStateAsync(client, path, "applied", null);
    }

    private static HttpClient NewHelpdeskClient(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private async Task<(Guid Tenant, Guid Owner, ExecutionActor Actor)> HelpdeskStageAsync(WebApplicationFactory<Program> host, HttpClient client)
    {
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Conversación");
        await AssistantTestData.EnableAsync(factory, tenant);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/organization/assistant/notice");
        return (tenant, owner.UserId, await AssistantExecutionActorTests.CaptureAsync(client));
    }

    private static async Task<AssistantActionToolData> ProposeThreadAsync(WebApplicationFactory<Program> host, ExecutionActor actor, string action,
        string? target, object[] values)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var prepared = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
        Assert.True(prepared.IsSuccess);
        using var active = services.GetRequiredService<IExecutionActorScope>().Enter(prepared.Value);
        var arguments = target is null ? JsonSerializer.SerializeToElement(new { action, values }) : JsonSerializer.SerializeToElement(new { action, target, values });
        var result = await services.GetRequiredService<ICapabilityReadOnlyScope>().RunAsync((IServiceProvider provider, CancellationToken ct) =>
            Builder(provider).ExecuteAsync(AssistantActionTools.ProposeKey, arguments, Turn(provider, false), false, ct), Ct);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return Assert.IsType<AssistantActionToolData>(result.Value.Action);
    }

    private static string Errors(AssistantActionToolData rejected)
    {
        Assert.NotEqual(AssistantActionToolData.Accepted, rejected.Outcome);
        return JsonSerializer.Serialize(rejected);
    }

    private async Task<string> ThreadCardAsync(Guid tenant, Guid owner, AssistantActionToolData accepted)
    {
        Assert.Equal(AssistantActionToolData.Accepted, accepted.Outcome);
        var resolution = accepted.Resolution!;
        var conversation = await AssistantTestData.ConversationAsync(factory, tenant, owner, Access.Business);
        var turn = AssistantTurn.Create(conversation.Id, factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        var proposal = await AssistantTestData.ProposalAsync(factory, tenant, conversation.Id, owner, resolution.Action.Id, resolution.Action.Version,
            new AssistantProposalValues(accepted.WrittenTarget, resolution.Values), resolution.TargetId, resolution.BaseVersion, resolution.SubjectUserIds,
            seal: new(turn.Id, resolution.Action.Key, resolution.TargetId, resolution.BaseVersion, resolution.NeedsScreen, resolution.References));
        turn.Bind(Guid.NewGuid(), proposal.MessageId, Guid.NewGuid());
        turn.OfferActions([resolution.Action.Key]);
        turn.Finish(nameof(AssistantTurnStatus.Complete));
        await FormFolderTestData.SaveAsync(factory, tenant, turn);
        return Root + proposal.Id;
    }

    private static async Task<HttpStatusCode> PostThreadAsync(HttpClient client, Guid id, string route, string key, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Threads}{id}/{route}") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }

    private static async Task<int> MessagesAsync(WebApplicationFactory<Program> host, Guid tenant, Guid id)
    {
        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<HelpdeskMessage>().CountAsync(row => row.RequestId == id, Ct);
    }

    internal static async Task<(Guid Id, Guid? Resolution)> SeedThreadAsync(WebApplicationFactory<Program> host, Guid tenant, Guid? author, string title,
        HelpdeskVisibility visibility, bool resolved = false)
    {
        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        var services = scope.ServiceProvider;
        // Sin autor, es de otra persona cualquiera de la organización.
        var period = author is { } user ? (await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(user, Ct))!.PeriodId!.Value : Guid.CreateVersion7();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-5);
        var row = HelpdeskRequest.Create(author ?? Guid.CreateVersion7(), period, HelpdeskRequestOrigin.Web, HelpdeskRequestType.Problem, title, "Detalle reservado",
            visibility, now).Value;
        var jira = row.Id.ToString("N")[^14..];
        Assert.True(row.LinkTicket(jira, "SOP-" + jira, now));
        var fact = resolved ? Resolve(row, now.AddMinutes(1), 1) : null;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(row, HelpdeskParticipant.ForAuthor(row));
            if (fact is not null) services.GetRequiredService<ApplicationDbContext>().Add(fact);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        return (row.Id, fact?.Id);
    }

    private static HelpdeskFact Resolve(HelpdeskRequest row, DateTime at, int status)
    {
        Assert.True(row.ApplyStatus(HelpdeskRequestStatus.Resolved, at));
        return row.RecordFact(HelpdeskFactKind.Resolution, "status:" + status, at);
    }

    private static async Task<Guid> ReopenAndResolveAsync(WebApplicationFactory<Program> host, Guid tenant, Guid id)
    {
        Guid resolution = default;
        await ChangeThreadAsync(host, tenant, id, (row, db, now) =>
        {
            Assert.True(row.ApplyStatus(HelpdeskRequestStatus.InProgress, now.AddMinutes(-2)));
            db.Add(row.RecordFact(HelpdeskFactKind.Reopening, "status:2", now.AddMinutes(-2)));
            var fact = Resolve(row, now.AddMinutes(-1), 3);
            db.Add(fact);
            resolution = fact.Id;
        });
        return resolution;
    }

    // Soporte lo toma: sigue abierto, con otra versión.
    private static Task TakeAsync(WebApplicationFactory<Program> host, Guid tenant, Guid id) => ChangeThreadAsync(host, tenant, id,
        (row, _, now) => Assert.True(row.ApplyStatus(HelpdeskRequestStatus.InProgress, now)));

    private static async Task ChangeThreadAsync(WebApplicationFactory<Program> host, Guid tenant, Guid id,
        Action<HelpdeskRequest, ApplicationDbContext, DateTime> change)
    {
        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var row = await services.GetRequiredService<IHelpdeskSyncRepository>().LockAsync(id, ct);
            change(row!, services.GetRequiredService<ApplicationDbContext>(), services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }
}
