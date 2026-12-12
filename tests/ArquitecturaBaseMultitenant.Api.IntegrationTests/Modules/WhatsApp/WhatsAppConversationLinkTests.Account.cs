using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppConversationLinkTests
{
    private const string AccountChatsPath = "/api/me/whatsapp/chats";
    private const string ChatLinkNotFound = "WhatsApp.ChatLink.NotFound";

    [Fact]
    public async Task My_account_verifies_only_its_chat_and_unlink_erases_every_copied_message()
    {
        await using var host = AccountHost();
        using var person = WhatsAppAttentionJourney.Client(host);
        var (account, organizationId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, person, Ct);
        var numberId = await ConnectAsync(person);
        var otherOrganizationId = await OrganizationJourney.StageAsync(factory, account, "Otra organización", Ct);
        await WhatsAppAttentionJourney.EnableAsync(factory, otherOrganizationId, Ct);
        await AccountJourney.AuthorizeAsync(person, "business", Ct, otherOrganizationId);
        var otherNumberId = await ConnectAsync(person);
        await AccountJourney.AuthorizeAsync(person, "consumer", Ct);

        var before = await ChatInAsync(person, organizationId);
        Assert.Equal("NoChat", before.GetProperty("link").GetString());
        Assert.False(string.IsNullOrWhiteSpace(before.GetProperty("displayNumber").GetString()));
        AssertNoNoticeWindow(before);

        var phone = WhatsAppAttentionJourney.NewPhone();
        await VerifyPhoneAsync(account.UserId, phone);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, numberId, phone, "Antes de vincular", Ct);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, otherNumberId, phone, "Otro chat", Ct);
        var unlinked = await ChatInAsync(person, organizationId);
        Assert.Equal("Unlinked", unlinked.GetProperty("link").GetString());
        AssertNoNoticeWindow(unlinked);
        var linkId = unlinked.GetProperty("linkId").GetGuid();
        var otherLinkId = (await ChatInAsync(person, otherOrganizationId)).GetProperty("linkId").GetGuid();

        using var stranger = WhatsAppAttentionJourney.Client(host);
        await AccountJourney.RegisterAsync(host, stranger, Ct);
        await AssertProblemAsync(await PostAsync(stranger, linkId, "code", new { }), HttpStatusCode.NotFound, ChatLinkNotFound);
        var requestKey = Guid.CreateVersion7().ToString();
        using (var request = await WhatsAppAttentionJourney.PostAsync(person, $"{AccountChatsPath}/{linkId}/code", new { }, Ct, requestKey))
            Assert.Equal(HttpStatusCode.Accepted, request.StatusCode);
        using (var replay = await WhatsAppAttentionJourney.PostAsync(person, $"{AccountChatsPath}/{linkId}/code", new { }, Ct, requestKey))
        {
            Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
            Assert.True(replay.Headers.Contains("Idempotent-Replayed"));
        }
        var code = await WhatsAppIdentityTests.CodeAsync(host.Services, phone);
        var wrong = code == "000000" ? "111111" : "000000";
        await AssertProblemAsync(await PostAsync(person, otherLinkId, "link", new { code }), HttpStatusCode.BadRequest, LoginCodeErrors.InvalidCode);
        await AssertProblemAsync(await PostAsync(person, linkId, "link", new { code = wrong }), HttpStatusCode.BadRequest, LoginCodeErrors.InvalidCode);
        Assert.Equal(1, (await CodeForAsync(host, phone)).FailedAttempts);

        var attempts = await Task.WhenAll(PostAsync(person, linkId, "link", new { code }), PostAsync(person, linkId, "link", new { code }));
        using var linked = Assert.Single(attempts, attempt => attempt.StatusCode == HttpStatusCode.OK);
        await AssertProblemAsync(Assert.Single(attempts, attempt => attempt != linked), HttpStatusCode.BadRequest, LoginCodeErrors.AlreadyUsedCode);
        var body = await WhatsAppAttentionJourney.JsonAsync(linked, Ct);
        Assert.Equal("Linked", body.GetProperty("link").GetString());
        Assert.True(body.GetProperty("noticesUntilUtc").GetDateTime() > (await CodeForAsync(host, phone)).CreatedAtUtc);
        await AssertProblemAsync(await PostAsync(person, linkId, "code", new { }), HttpStatusCode.Conflict, WhatsAppErrors.ChatAlreadyLinkedCode);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, numberId, phone, "Después de vincular", Ct);
        Assert.Equal(["Después de vincular"], await TextsAsync(person, linkId));

        using var removed = await person.DeleteAsync($"/api/me/whatsapp/conversations/{linkId}/link", Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        var after = await ChatInAsync(person, organizationId);
        Assert.Equal(linkId, after.GetProperty("linkId").GetGuid());
        Assert.Equal("Unlinked", after.GetProperty("link").GetString());
        AssertNoNoticeWindow(after);
        using var hidden = await person.GetAsync($"/api/me/whatsapp/conversations/{linkId}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<WhatsAppLinkedMessage>().AnyAsync(message => message.LinkId == linkId, Ct));
        var row = await db.Set<WhatsAppConversationLink>().SingleAsync(link => link.Id == linkId, Ct);
        Assert.Null(row.ConsumerName);
        Assert.Null(row.LastMessagePreview);
        Assert.Null(row.LastMessageAtUtc);

        await SuspendOrganizationAsync(host, otherOrganizationId);
        var suspended = await ChatInAsync(person, otherOrganizationId);
        Assert.Equal("Suspended", suspended.GetProperty("organizationStatus").GetString());
        AssertNoNoticeWindow(suspended);
        await AssertProblemAsync(await PostAsync(person, otherLinkId, "code", new { }), HttpStatusCode.NotFound, ChatLinkNotFound);
    }

    [Fact]
    public async Task The_same_account_quota_covers_login_methods_and_conversation_link_codes()
    {
        await using var host = AccountHost(dailyLimit: "1");
        using var person = WhatsAppAttentionJourney.Client(host);
        var (account, organizationId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, person, Ct);
        var numberId = await ConnectAsync(person);
        await AccountJourney.AuthorizeAsync(person, "consumer", Ct);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await VerifyPhoneAsync(account.UserId, phone);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, numberId, phone, "Hola", Ct);
        var linkId = (await ChatInAsync(person, organizationId)).GetProperty("linkId").GetGuid();
        using (var accepted = await WhatsAppAttentionJourney.PostAsync(person, "/api/me/login-methods",
            new { channel = "whatsapp", phone = new { country = "AR", number = WhatsAppAttentionJourney.NewPhone() } }, Ct))
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);

        using var rejected = await PostAsync(person, linkId, "code", new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.True(rejected.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        var problem = await WhatsAppAttentionJourney.JsonAsync(rejected, Ct);
        Assert.Equal(WhatsAppCodeErrors.AccountDailyLimitCode, problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("retryAfter").GetInt32() > 0);
    }

    [Fact]
    public async Task Expired_codes_and_reassigned_numbers_do_not_link_the_previous_account()
    {
        await using var host = AccountHost();
        using var person = WhatsAppAttentionJourney.Client(host);
        var (account, organizationId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, person, Ct);
        var numberId = await ConnectAsync(person);
        await AccountJourney.AuthorizeAsync(person, "consumer", Ct);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await VerifyPhoneAsync(account.UserId, phone);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, numberId, phone, "Hola", Ct);
        var linkId = (await ChatInAsync(person, organizationId)).GetProperty("linkId").GetGuid();
        using (var accepted = await PostAsync(person, linkId, "code", new { }))
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var code = await WhatsAppIdentityTests.CodeAsync(host.Services, phone);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var row = await db.LoginCodes.SingleAsync(item => item.Destination == phone, ct);
                db.Entry(row).Property(item => item.ExpiresAtUtc).CurrentValue = row.CreatedAtUtc.AddSeconds(-1);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        await AssertProblemAsync(await PostAsync(person, linkId, "link", new { code }), HttpStatusCode.BadRequest, LoginCodeErrors.ExpiredCode);
        using var next = WhatsAppAttentionJourney.Client(host);
        var nextAccount = await AccountJourney.RegisterAsync(host, next, Ct);
        await MovePhoneAsync(account.UserId, nextAccount.UserId, phone);
        await AssertProblemAsync(await PostAsync(person, linkId, "link", new { code }), HttpStatusCode.NotFound, ChatLinkNotFound);
    }

    private WebApplicationFactory<Program> AccountHost(string dailyLimit = "10") =>
        WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:PhoneNumberId"] = WhatsAppAttentionJourney.NewNumberId(),
            ["WhatsApp:AccessToken"] = "fixture-token",
            ["WhatsApp:DailyAccountCodeLimit"] = dailyLimit,
        }).WithFakeCloud();

    private static async Task<string> ConnectAsync(HttpClient client)
    {
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        using var response = await WhatsAppAttentionJourney.ConnectAsync(client, numberId, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return numberId;
    }

    private static async Task<JsonElement> ChatInAsync(HttpClient client, Guid organizationId)
    {
        using var response = await client.GetAsync(AccountChatsPath, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Assert.Single((await WhatsAppAttentionJourney.JsonAsync(response, Ct)).GetProperty("items").EnumerateArray(),
            item => item.GetProperty("organizationId").GetGuid() == organizationId);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid linkId, string action, object body) =>
        WhatsAppAttentionJourney.PostAsync(client, $"{AccountChatsPath}/{linkId}/{action}", body, Ct);

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Equal(code, (await WhatsAppAttentionJourney.JsonAsync(response, Ct)).GetProperty("code").GetString());
        }
    }

    private static async Task<LoginCode> CodeForAsync(WebApplicationFactory<Program> host, string phone)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().LoginCodes.AsNoTracking()
            .SingleAsync(row => row.Destination == phone, Ct);
    }

    private static void AssertNoNoticeWindow(JsonElement row) =>
        Assert.True(!row.TryGetProperty("noticesUntilUtc", out var value) || value.ValueKind == JsonValueKind.Null);

    private static async Task SuspendOrganizationAsync(WebApplicationFactory<Program> host, Guid organizationId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var suspended = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var organization = await services.GetRequiredService<ITenantRepository>().GetByIdAsync(organizationId, ct);
            return organization!.Suspend();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(suspended.IsSuccess);
    }
}
