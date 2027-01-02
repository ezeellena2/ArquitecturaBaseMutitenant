using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Notifications;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>N1: la decisión deja una sola novedad a quien cargó, privada de su período y visible solo mientras ve el formulario.</summary>
public sealed partial class FormActionExecutionTests
{
    private const string Entries = "/api/notifications/entries";

    [Fact]
    public async Task A_decision_leaves_one_private_notice_that_is_found_saved_and_gone_after_coming_back()
    {
        var stage = await DecisionStageAsync("Novedades de decisiones");
        using var author = stage.Author;
        using var approver = stage.Approver;
        var record = await PendingAsync(stage);

        // Dos copias deciden a la vez: una gana y queda una sola novedad.
        var decisions = await Task.WhenAll(DecideAsync(approver, stage, record), DecideAsync(approver, stage, record));
        Assert.Single(decisions, status => status == HttpStatusCode.OK);

        var bell = (await ReadAsync(author, "/api/notifications")).GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("group").GetString() == "News");
        var id = bell.GetProperty("id").GetString()!;
        Assert.Equal("formApproved", bell.GetProperty("kind").GetString());
        Assert.False(bell.GetProperty("read").GetBoolean());
        Assert.Equal($"/org/formularios/{stage.FormId:D}/respuestas/{record:D}/completa", bell.GetProperty("link").GetString());
        // Quien decidió no recibe nada y no ve la ajena.
        Assert.Empty((await ReadAsync(approver, Entries)).GetProperty("items").EnumerateArray());
        foreach (var (method, path) in new[] { (HttpMethod.Get, ""), (HttpMethod.Put, "/saved"), (HttpMethod.Delete, "/saved") })
            Assert.Equal(HttpStatusCode.NotFound, await SendAsync(approver, method, $"{Entries}/{id}{path}"));

        var page = await ReadAsync(author, Entries);
        Assert.Equal(90, page.GetProperty("retentionDays").GetInt32());
        Assert.Empty(page.GetProperty("missing").EnumerateArray());
        var entry = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(id, entry.GetProperty("id").GetString());
        var subject = entry.GetProperty("subject").GetString()!;
        Assert.EndsWith("-000001", subject, StringComparison.Ordinal);
        Assert.Contains(subject, entry.GetProperty("text").GetString(), StringComparison.Ordinal);
        foreach (var (search, count) in new[] { ("1", 1), (subject, 1), (subject.Replace("-000001", "-1", StringComparison.Ordinal), 1),
            ("10", 0), ("OTRO-1", 0), (entry.GetProperty("label").GetString()!, 1) })
            Assert.Equal(count, (await ReadAsync(author, $"{Entries}?search={Uri.EscapeDataString(search)}")).GetProperty("items").GetArrayLength());

        // El Asistente encuentra la misma, sin marcarla, y a quien decidió no le muestra nada. Por MCP no existe.
        Assert.Equal([subject], await AskHistoryAsync(stage, stage.AuthorId, "1"));
        Assert.Empty(await AskHistoryAsync(stage, stage.ApproverId, "1"));
        Assert.Single((await ReadAsync(author, Entries + "?state=Unread")).GetProperty("items").EnumerateArray());

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(author, HttpMethod.Put, $"{Entries}/{id}/saved"));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(author, HttpMethod.Put, $"{Entries}/{id}/saved"));
        Assert.Single((await ReadAsync(author, Entries + "?state=Saved")).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(author, HttpMethod.Post, $"/api/notifications/{id}/read"));
        Assert.Empty((await ReadAsync(author, Entries + "?state=Unread")).GetProperty("items").EnumerateArray());
        var kept = await ReadAsync(author, $"{Entries}/{id}");
        Assert.Equal((true, true, entry.GetProperty("expiresAtUtc").GetString()),
            (kept.GetProperty("read").GetBoolean(), kept.GetProperty("saved").GetBoolean(), kept.GetProperty("expiresAtUtc").GetString()));

        // Sin el módulo se nombra a quien tenía novedades, y nada más. Al prenderlo vuelven.
        await FormPublicationExecutionTests.SetFormsEnabledAsync(factory.Services, stage.TenantId, enabled: false);
        var off = await ReadAsync(author, Entries);
        Assert.Equal("Formularios", off.GetProperty("moduleOff").GetString());
        Assert.Empty(off.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, (await ReadAsync(approver, Entries)).GetProperty("moduleOff").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(author, HttpMethod.Get, $"{Entries}/{id}"));
        await FormPublicationExecutionTests.SetFormsEnabledAsync(factory.Services, stage.TenantId, enabled: true);
        Assert.Single((await ReadAsync(author, Entries)).GetProperty("items").EnumerateArray());

        // Otro período de la misma persona empieza de cero, aunque la fila todavía exista.
        await InTenantAsync(factory.Services, stage.TenantId, provider => provider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(async ct =>
            {
                var member = await provider.GetRequiredService<ApplicationDbContext>().Members.SingleAsync(row => row.Id == stage.AuthorMemberId, ct);
                var period = member.PeriodId!.Value;
                await provider.GetRequiredService<INoticeEntryCleanupRepository>().DeletePeriodAsync(member.Id, Guid.CreateVersion7(), ct);
                Assert.Equal(1, await provider.GetRequiredService<ApplicationDbContext>().Set<NoticeEntry>().CountAsync(row => row.MembershipPeriodId == period, ct));
                await provider.GetRequiredService<INoticeEntryCleanupRepository>().DeletePeriodAsync(member.Id, period, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct));
        Assert.Empty((await ReadAsync(author, Entries)).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(author, HttpMethod.Get, $"{Entries}/{id}"));
    }

    [Fact]
    public async Task A_rolled_back_or_own_decision_leaves_nothing_and_two_people_deciding_for_each_other_both_finish()
    {
        var stage = await DecisionStageAsync("Decisiones cruzadas", bothDecide: true);
        using var author = stage.Author;
        using var approver = stage.Approver;
        var fromAuthor = await PendingAsync(stage);
        var fromApprover = await PendingAsync(stage, stage.ApproverId);

        var undone = await InTenantAsync(factory.Services, stage.TenantId, provider => provider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(async ct =>
            {
                Assert.True(await provider.GetRequiredService<INoticeHistoryWriter>().AddAsync(new NoticeHistoryItem("formApproved", stage.AuthorId,
                    stage.FormId, fromAuthor, Guid.CreateVersion7(), provider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, "Visita", "V-000001"), ct));
                return Result.Failure(FormApprovalErrors.NotFound);
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(undone.IsFailure);
        Assert.Empty((await ReadAsync(author, Entries)).GetProperty("items").EnumerateArray());

        var crossed = await Task.WhenAll(DecideAsync(approver, stage, fromAuthor), DecideAsync(author, stage, fromApprover));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK], crossed);
        Assert.Single((await ReadAsync(author, Entries)).GetProperty("items").EnumerateArray());
        Assert.Single((await ReadAsync(approver, Entries)).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task The_daily_cleanup_finds_expired_notices_under_row_security_and_keeps_the_rest()
    {
        var stage = await DecisionStageAsync("Limpieza de novedades");
        stage.Author.Dispose();
        stage.Approver.Dispose();
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await InTenantAsync(factory.Services, stage.TenantId, provider => provider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(async ct =>
            {
                foreach (var occurredAtUtc in new[] { nowUtc.AddDays(-91), nowUtc.AddDays(-89) })
                    Assert.True(await provider.GetRequiredService<INoticeHistoryWriter>().AddAsync(new NoticeHistoryItem("formRejected",
                        stage.AuthorId, stage.FormId, Guid.CreateVersion7(), Guid.CreateVersion7(), occurredAtUtc, "Visita", "V-000009"), ct));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct));
        await using (var scope = factory.Services.CreateAsyncScope())
            Assert.Contains(stage.TenantId, (await scope.ServiceProvider.GetRequiredService<INoticeHistoryService>()
                .ListOrganizationsWithExpiredAsync(Ct)).Value);

        await ActivatorUtilities.CreateInstance<NotificationReadCleanupJob>(factory.Services).RunAsync(Ct);

        Assert.Equal(nowUtc.AddDays(-89), await InTenantAsync(factory.Services, stage.TenantId, provider => provider
            .GetRequiredService<ApplicationDbContext>().Set<NoticeEntry>().Select(row => row.OccurredAtUtc).SingleAsync(Ct)), TimeSpan.FromMilliseconds(1));
    }

    private sealed record DecisionStage(HttpClient Author, HttpClient Approver, Guid TenantId, Guid AuthorId, Guid AuthorMemberId,
        Guid ApproverId, Guid FormId, StructuredRecordCapture Capture);

    private async Task<DecisionStage> DecisionStageAsync(string name, bool bothDecide = false)
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, name);
        var approver = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, approver, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        var role = Role.Create("Supervisor", null, RoleScope.Organization, null, [Permissions.Forms.ApprovalsDecide, Permissions.Forms.RecordsCreate]).Value;
        var ownerMember = await InTenantAsync(factory.Services, tenantId, provider => provider.GetRequiredService<ApplicationDbContext>().Members
            .Where(row => row.UserId == ownerId).Select(row => row.Id).SingleAsync(Ct));
        var setup = await InTenantAsync(factory.Services, tenantId, provider => provider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(_ =>
            {
                var context = provider.GetRequiredService<ApplicationDbContext>();
                context.AddRange(role, RoleAssignment.Assign(memberId, role.Id, RoleScope.Organization, null, null).Value);
                if (bothDecide) context.Add(RoleAssignment.Assign(ownerMember, role.Id, RoleScope.Organization, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct));
        Assert.True(setup.IsSuccess);
        await AccountJourney.AuthorizeAsync(approver, "business", Ct, tenantId);
        if (bothDecide) await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenantId);
        var capture = await PrepareCaptureAsync(factory.Services, tenantId, ownerId,
            [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.RequestApproval) { RoleId = role.Id }])]);
        return new DecisionStage(owner, approver, tenantId, ownerId, ownerMember, account.UserId, capture.DefinitionId, capture);
    }

    private async Task<string[]> AskHistoryAsync(DecisionStage stage, Guid userId, string search)
    {
        using var chat = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<ICurrentUser>(_ => new HistoryReader(userId))));
        return await InTenantAsync(chat.Services, stage.TenantId, provider => provider.GetRequiredService<ICapabilityReadOnlyScope>()
            .RunAsync<IEnumerable<IReadCapabilitySource>, string[]>(async (sources, ct) =>
            {
                var source = sources.Single(item => item.Capabilities.Any(read => read.Key == "my_notice_history"));
                var capability = source.Capabilities.Single(item => item.Key == "my_notice_history");
                Assert.False(capability.Exposure.Allows(CapabilityChannel.Mcp, Access.Business));
                var answer = await source.ExecuteAsync(capability, new CapabilityArguments(JsonSerializer.SerializeToElement(new { search })), ct);
                Assert.True(answer.IsSuccess, answer.IsFailure ? answer.Error.Code : null);
                return [.. Assert.IsType<CapabilityValue<NoticeEntryListResponse>>(answer.Value).Value.Items.Select(item => item.Subject)];
            }, Ct));
    }

    private sealed class HistoryReader(Guid userId) : ICurrentUser
    {
        public Guid? UserId => userId;
        public Access? Access => Domain.Users.Access.Business;
    }

    private async Task<Guid> PendingAsync(DecisionStage stage, Guid? userId = null)
    {
        var input = userId is { } respondent
            ? stage.Capture with { SourceKey = Guid.NewGuid().ToString("N"), Respondent = StructuredRecipient.Member(respondent) } : stage.Capture;
        var saved = await AsCaptureScopeAsync(factory.Services, stage.TenantId,
            services => services.GetRequiredService<IFormRecordService>().CaptureAsync(input, Ct));
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        var action = Assert.Single(await ActionsAsync(factory.Services, stage.TenantId, saved.Value.RecordId));
        Assert.True((await DeliverAsync(factory.Services, stage.TenantId, action.Id)).IsSuccess);
        return saved.Value.RecordId;
    }

    private async Task<HttpStatusCode> DecideAsync(HttpClient client, DecisionStage stage, Guid recordId)
    {
        // Sin filtrar por estado: la segunda de dos decisiones a la vez manda la versión que leyó, aunque ya esté decidida.
        var version = await InTenantAsync(factory.Services, stage.TenantId, provider => provider.GetRequiredService<ApplicationDbContext>()
            .Set<FormApprovalTask>().AsNoTracking().Where(row => row.RecordId == recordId).Select(row => row.Version).SingleAsync(Ct));
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{FormsTestData.Forms}/{stage.FormId:D}/records/{recordId:D}/decision")
        {
            Content = JsonContent.Create(new { decision = "Approve", version }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string path)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }
}
