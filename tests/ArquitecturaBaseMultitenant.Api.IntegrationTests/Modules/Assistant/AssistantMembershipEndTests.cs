using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant.AssistantBudgetWorld;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>AV-00J. Al quitar a alguien se borra su chat en esa organización, aun si acaba de empezar a escribir.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantMembershipEndTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private DateTime NowUtc => factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

    [Fact]
    public async Task Removing_five_or_five_hundred_chats_including_saved_ones_takes_the_same_number_of_queries()
    {
        var sql = new RequestSqlRecorder();
        await using var host = sql.Attach(factory);
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var admin = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenantId = await OrganizationJourney.StageAsync(host, admin, "Limpieza del chat", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenantId);

        Assert.Equal(await RemoveAsync(5), await RemoveAsync(500));

        async Task<int> RemoveAsync(int count)
        {
            using var client = AssistantTestData.Client(factory);
            var user = await AccountJourney.RegisterAsync(factory, client, Ct);
            var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, user.UserId, Ct);
            await WriteAsync(tenantId, db =>
            {
                var now = NowUtc;
                for (var index = 0; index < count; index++)
                {
                    var chat = AssistantConversation.Create(user.UserId, Access.Business, now);
                    if (index % 2 == 0) chat.Update("Guardada", true, now);
                    db.AddRange(chat, AssistantMessage.Create(chat.Id, "User", "Complete", "Hola", now));
                }
            });
            var url = await RemovalUrlAsync(owner, memberId);
            sql.Take();
            using var removed = await owner.DeleteAsync(url, Ct);
            Assert.True(removed.StatusCode == HttpStatusCode.NoContent, await removed.Content.ReadAsStringAsync(Ct));
            var queries = sql.Take().Count(command => command.Sql.Contains("Assistant", StringComparison.Ordinal));
            await AssertEmptyAsync(tenantId, user.UserId);
            Assert.True(queries > 0);
            return queries;
        }
    }

    private const string Chats = "/api/organization/assistant/conversations";

    [Fact]
    public async Task Removal_waits_for_the_first_write_and_erases_the_new_chat_too()
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<AssistantConversation>().Any());
        await using var host = factory.WithWebHostBuilder(hold.Install);
        using var owner = AssistantTestData.Client(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var (_, user, tenantId, memberId, _) = await JoinAsync(owner, client);
        var url = await RemovalUrlAsync(owner, memberId);

        var (saved, removed) = await hold.RaceAsync(host.Services,
            () => AccountJourney.PostAsync(client, Chats, new { }, Ct), () => owner.DeleteAsync(url, Ct), Ct);

        using var created = await saved;
        using var deleted = await removed;
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        Assert.True(deleted.StatusCode == HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync(Ct));
        Assert.True(hold.SecondWaited);
        await AssertEmptyAsync(tenantId, user.UserId);
    }

    [Fact]
    public async Task An_audio_upload_queued_behind_removal_cannot_leave_a_new_recording_or_spend_quota()
    {
        var hold = new CommitHold(context => context.ChangeTracker.Entries<Member>().Any(row => row.Entity.Status == MemberStatus.Removed));
        var speech = new AssistantAudioTests.Speech();
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            hold.Install(builder);
            builder.UseSetting("Speech:OpenAI:ApiKey", "simulated-only");
            builder.ConfigureTestServices(services => services.AddSingleton<IAssistantSpeechClient>(speech));
        });
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var (_, user, tenantId, memberId, _) = await JoinAsync(owner, client);
        var url = await RemovalUrlAsync(owner, memberId);

        var (removed, uploaded) = await hold.RaceAsync(host.Services, () => owner.DeleteAsync(url, Ct),
            () => AssistantAudioTests.UploadAsync(client, Guid.NewGuid(), AssistantAudioTests.Webm(1)), Ct);

        using var deleted = await removed;
        using var denied = await uploaded;
        Assert.True(deleted.StatusCode == HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync(Ct));
        Assert.True(hold.SecondWaited, await denied.Content.ReadAsStringAsync(Ct));
        Assert.Contains(denied.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.NotFound });
        Assert.Equal(0, speech.Calls);
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<AssistantAudio>().AnyAsync(row => row.OwnerUserId == user.UserId, Ct));
        Assert.False(await db.Set<AssistantFinancialOperation>().AnyAsync(row => row.ScopeTenantId == tenantId, Ct));
    }

    private async Task<(Guid AdminId, AccountJourney User, Guid TenantId, Guid MemberId, Guid RoleId)> JoinAsync(
        HttpClient owner, HttpClient client)
    {
        var admin = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, admin, "Conversación en curso", Ct);
        await AssistantTestData.EnableAsync(factory, tenantId);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenantId);
        var role = await OrganizationUserActionScenarios.CreateRoleAsync(owner, "Consultas", Permissions.Assistant.Use, null, Ct);
        var user = await AccountJourney.RegisterAsync(factory, client, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, user.UserId, Ct);
        await OrganizationUserActionScenarios.AssignAsync(owner, memberId, [role], Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/organization/assistant/notice");
        return (admin.UserId, user, tenantId, memberId, role);
    }

    [Fact]
    public async Task Rejoining_does_not_revive_private_content_or_cancel_other_peoples_or_organizations_work()
    {
        using var owner = AssistantTestData.Client(factory);
        using var client = AssistantTestData.Client(factory);
        var (adminId, user, tenantId, memberId, roleId) = await JoinAsync(owner, client);
        var otherId = await OrganizationJourney.StageAsync(factory, user, "Otra organización", Ct);
        var other = await SaveAsync(otherId, user.UserId, user.UserId);
        var colleague = await SaveAsync(tenantId, adminId, user.UserId);
        var own = await SaveAsync(tenantId, user.UserId, adminId);
        using var before = await client.GetAsync($"{Chats}/{own.Chat}", Ct);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        var actor = await AssistantExecutionActorTests.CaptureAsync(client);
        var files = await AddPrivateContentAsync(tenantId, user.UserId, own);
        using var removed = await owner.DeleteAsync(await RemovalUrlAsync(owner, memberId), Ct);
        Assert.True(removed.StatusCode == HttpStatusCode.NoContent, await removed.Content.ReadAsStringAsync(Ct));

        await AssertErasedAsync(tenantId, user.UserId, own);
        await AssertKeptAsync(otherId, other);
        await AssertKeptAsync(tenantId, colleague);
        await MembershipInvitation.InviteAsync(factory, owner, tenantId, user.Email.Value, [roleId], Ct);
        using var returning = AssistantTestData.Client(factory);
        await MembershipInvitation.AcceptByLoginAsync(factory, returning, user.Email.Value, Ct);
        await AccountJourney.AuthorizeAsync(returning, "business", Ct, tenantId);
        await FinishLateAsync(actor, own);
        using var old = await returning.GetAsync($"{Chats}/{own.Chat}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, old.StatusCode);
        var page = await returning.GetFromJsonAsync<JsonElement>(Chats, Ct);
        Assert.Empty(page.GetProperty("items").EnumerateArray());
        await AssistantReleasedFiles.AssertGoneAsync(factory.Services, files);
    }

    // Si el turno intenta entregar el resultado cuando la persona ya volvió, termina detenido y devuelve su reserva.
    private async Task FinishLateAsync(ExecutionActor actor, Saved own)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var entered = services.GetRequiredService<IExecutionActorScope>().Enter(actor);
        var completed = await services.GetRequiredService<IAssistantTurnService>().CompleteAsync(own.Turn, own.Lease, "Complete", null, Ct);
        Assert.True(completed.IsSuccess, completed.Error.Code);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var work = await db.Set<AssistantTurnWork>().AsNoTracking().SingleAsync(row => row.Id == own.Turn, Ct);
        Assert.Equal(AssistantTurnStatus.Stopped, work.Status);
        var operation = await db.Set<AssistantFinancialOperation>().AsNoTracking().SingleAsync(row => row.Id == own.Turn, Ct);
        Assert.Equal(AssistantFinancialState.Released, operation.State);
    }

    private sealed record Saved(Guid Chat, Guid Copy, Guid Turn, Guid Lease);

    private async Task<Saved> SaveAsync(Guid tenantId, Guid userId, Guid subject)
    {
        var now = NowUtc;
        var chat = AssistantConversation.Create(userId, Access.Business, now);
        chat.Update("Guardada", true, now);
        var copy = AssistantDurableOperation.Create(userId, Access.Business, Guid.CreateVersion7(), "hash", "/quick", chat.Id,
            "assistant.quick", 200, null, "{}", "active_users", now, [subject]);
        var turn = AssistantTurn.Create(chat.Id, now);
        var work = AssistantTurnWork.Create(turn.Id, userId, Access.Business, tenantId, TenantKind.Business, "es-AR", "UTC",
            null, Guid.CreateVersion7(), "modelo", "medium", AssistantKeyFunding.OwnKey, now, now.AddMinutes(5));
        var lease = Guid.CreateVersion7();
        Assert.True(work.Claim(lease, now, TimeSpan.FromMinutes(4)));
        await WriteAsync(tenantId, db => db.AddRange(chat, copy, turn, work, AssistantSnapshotRetentionIndex.Create(copy.Id, tenantId, now)));
        return new(chat.Id, copy.Id, turn.Id, lease);
    }

    private async Task<string[]> AddPrivateContentAsync(Guid tenantId, Guid userId, Saved own)
    {
        await AssistantTestData.ProposalAsync(factory, tenantId, own.Chat, userId, "roles.create", 1,
            new AssistantProposalValues(null, [AssistantTestData.Written("name", "Ventas")]));
        var attachment = await AssistantReleasedFiles.StoreAsync(factory.Services);
        var audio = await AssistantReleasedFiles.StoreAsync(factory.Services);
        var pending = await AssistantReleasedFiles.StoreAsync(factory.Services);
        var now = NowUtc;
        var message = AssistantMessage.Create(own.Chat, "Assistant", "Complete", "El reporte", now);
        var report = AssistantReport.Create(Guid.CreateVersion7(), own.Chat, message.Id, userId, "members", 1,
            """{"dataset":"members","version":1,"filters":[],"groupBy":[],"metrics":[{"key":"count"}],"sort":[]}""", [], now);
        await WriteAsync(tenantId, db =>
        {
            var uploaded = AssistantAttachment.Create(own.Chat, "planilla.pdf", "application/pdf", attachment, 3, now);
            var question = AssistantMessage.Create(own.Chat, "User", "Complete", "Revisá la planilla.", now);
            uploaded.Bind(question.Id);
            db.AddRange(message, report, question, uploaded);
            db.AddRange(AssistantReleasedFiles.Recording(audio, userId, now, own.Chat));
            var reservation = AddUsage(db, now, tenantId, userId, own.Turn);
            db.AddRange(AssistantReleasedFiles.Recording(pending, userId, now, null, reservation));
        });
        return [attachment, audio, pending];
    }

    // Un gasto cerrado, el turno en curso y la reserva de una grabación que todavía no se transcribió.
    private static Guid AddUsage(ApplicationDbContext db, DateTime now, Guid tenantId, Guid userId, Guid turnId)
    {
        var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var month = AssistantBudgetMonth.Create(tenantId, DateOnly.FromDateTime(start), "UTC", start, start.AddMonths(1));
        var day = DateOnly.FromDateTime(now);
        var quota = AssistantOwnKeyDailyQuota.Create(userId, day);
        var spent = Reserve(Guid.CreateVersion7());
        quota.Consume();
        spent.MarkInvoked();
        var call = AssistantFinancialCall.Create(spent.Id, 1, false, Price(), 100, 50, Usd(1));
        call.FinalizeUsage();
        spent.Complete(now);
        var pending = Reserve(Guid.CreateVersion7());
        db.AddRange(month, quota, spent, call, AssistantUsageFact.Create(spent, call), pending, Reserve(turnId));
        return pending.Id;

        AssistantFinancialOperation Reserve(Guid id)
        {
            quota.Reserve();
            return AssistantFinancialOperation.Create(id, new(userId, Access.Business, tenantId), AssistantKeyFunding.OwnKey,
                day, 50, month.Id, Usd(100), Usd(2), Price(), null, now);
        }

        static AssistantPriceSnapshot Price() => AssistantPriceSnapshot.Create(Guid.CreateVersion7(), "modelo", "v1",
            Usd(.1m), Usd(.5m), Usd(.125m), Usd(.2m), Usd(.01m), null, null, null, null, null, null);
    }

    private async Task AssertErasedAsync(Guid tenantId, Guid userId, Saved own)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<AssistantConversation>().AnyAsync(row => row.OwnerUserId == userId, Ct));
        Assert.False(await db.Set<AssistantMessage>().AnyAsync(row => row.ConversationId == own.Chat, Ct));
        Assert.False(await db.Set<AssistantProposal>().AnyAsync(row => row.ConversationId == own.Chat, Ct));
        Assert.False(await db.Set<AssistantReport>().AnyAsync(row => row.ConversationId == own.Chat, Ct));
        Assert.False(await db.Set<AssistantAudio>().AnyAsync(row => row.OwnerUserId == userId, Ct));
        Assert.False(await db.Set<AssistantTurn>().AnyAsync(row => row.Id == own.Turn, Ct));
        Assert.True((await db.Set<AssistantTurnWork>().SingleAsync(row => row.Id == own.Turn, Ct)).StopRequested);
        var copy = await db.Set<AssistantDurableOperation>().SingleAsync(row => row.Id == own.Copy, Ct);
        Assert.Null(copy.SnapshotJson);
        Assert.Null(copy.QuickKey);
        Assert.Empty(copy.SubjectUserIds);
        Assert.False(await db.Set<AssistantSnapshotRetentionIndex>().AnyAsync(row => row.OperationId == own.Copy, Ct));

        var usage = await db.Set<AssistantUsageFact>().SingleAsync(row => row.UserId == userId, Ct);
        var reader = services.GetRequiredService<IAssistantFinanceReader>();
        var month = usage.BudgetMonthId!.Value;
        Assert.Equal(1m, (await reader.FindMonthCostAsync(month, usage.Funding, Ct)).UsedCost!.Amount);
        Assert.Equal(3m, await reader.FindCommittedAndReservedAmountAsync(month, usage.Funding, Ct));
        var quota = await db.Set<AssistantOwnKeyDailyQuota>().SingleAsync(row => row.UserId == userId, Ct);
        Assert.Equal((1, 1), (quota.ConsumedQueries, quota.ReservedQueries));
        var operations = await db.Set<AssistantFinancialOperation>().Where(row => row.ScopeTenantId == tenantId).ToArrayAsync(Ct);
        Assert.All(operations, row =>
        {
            Assert.False(row.ContentDeleted);
            Assert.Equal(userId, row.UserId);
        });
        Assert.Equal(AssistantFinancialState.Reserved, Assert.Single(operations, row => row.Id == own.Turn).State);
        Assert.Single(operations, row => row.State == AssistantFinancialState.Released);
    }

    private async Task AssertKeptAsync(Guid tenantId, Saved saved)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True((await db.Set<AssistantConversation>().SingleAsync(row => row.Id == saved.Chat, Ct)).IsSaved);
        Assert.False((await db.Set<AssistantTurnWork>().SingleAsync(row => row.Id == saved.Turn, Ct)).StopRequested);
        Assert.NotNull((await db.Set<AssistantDurableOperation>().SingleAsync(row => row.Id == saved.Copy, Ct)).SnapshotJson);
        Assert.True(await db.Set<AssistantSnapshotRetentionIndex>().AnyAsync(row => row.OperationId == saved.Copy, Ct));
    }

    private static async Task<string> RemovalUrlAsync(HttpClient owner, Guid memberId)
    {
        var member = await owner.GetFromJsonAsync<JsonElement>($"/api/users/{memberId}", Ct);
        return $"/api/users/{memberId}?version={member.GetProperty("version").GetUInt32()}";
    }

    private async Task WriteAsync(Guid tenantId, Action<ApplicationDbContext> seed)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            seed(services.GetRequiredService<ApplicationDbContext>());
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private async Task AssertEmptyAsync(Guid tenantId, Guid ownerId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<AssistantConversation>().AnyAsync(row => row.OwnerUserId == ownerId, Ct));
    }
}
