using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>H6. Desde una reserva HTTP hasta el borrado del pedido privado, con MP4 ficticio y almacenamiento local.</summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class HelpdeskVideoJourneyTests(ApiFactory factory)
{
    private const string Base = "/api/organization/helpdesk";
    private const string Videos = Base + "/videos";
    private const string Requests = Base + "/requests";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_completed_grant_links_once_and_only_its_private_request_can_play_the_video()
    {
        var tools = LocalVideoSanitizerTests.Tools();
        var bytes = await LocalVideoSanitizerTests.PatternAsync(tools, audio: false);
        using var host = WithVideo(tools);
        using var first = Client(host);
        using var second = Client(host);
        var tenant = await EnableAsync(host, first, "Video privado");
        Assert.NotEqual(tenant, await EnableAsync(host, second, "Otra organización"));
        var limits = (await first.GetFromJsonAsync<JsonElement>(Base + "/limits", Ct)).GetProperty("video");
        Assert.Contains(limits.GetProperty("mediaTypes").EnumerateArray(), item => item.GetString() == "video/mp4");
        Assert.True(limits.GetProperty("maxBytes").GetInt64() >= bytes.Length);
        Assert.Equal(4 * 1024 * 1024, limits.GetProperty("blockBytes").GetInt32());

        var key = Guid.NewGuid();
        var grant = await ReserveAsync(first, key, bytes.Length);
        Assert.Equal(grant, await ReserveAsync(first, key, bytes.Length));
        await DenyUploadAsync(second, grant, bytes);
        using var block = await UploadAsync(first, grant, bytes);
        Assert.Equal(HttpStatusCode.NoContent, block.StatusCode);
        await CompleteAsync(first, grant);
        await CompleteAsync(first, grant);
        using var stolen = await SubmitAsync(second, Guid.NewGuid(), grant);
        Assert.Equal(HttpStatusCode.NotFound, stolen.StatusCode);

        var request = await CreateOnceAsync(first, grant);
        var path = $"{Requests}/{request}";
        var detail = await first.GetFromJsonAsync<JsonElement>(path, Ct);
        var capture = Assert.Single(detail.GetProperty("captures").EnumerateArray());
        Assert.True(capture.GetProperty("isVideo").GetBoolean());
        var file = capture.GetProperty("fileId").GetGuid();
        var video = $"{path}/captures/{file}";
        using var foreign = await second.PostAsync(video + "/playback", null, Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        await AssertPlaybackAsync(first, video);
        await ResolveAndPublishAsync(host.Services, tenant, request);
        await AssertPlatformRevocationAsync(host, tenant, request, file);

        var closed = await first.GetFromJsonAsync<JsonElement>(path, Ct);
        using var deleted = await first.DeleteAsync($"{path}?version={closed.GetProperty("version").GetUInt32()}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await DenyRangeAsync(first, video, HttpStatusCode.NotFound);
        await HelpdeskFileDeletion.DeliverAsync(host, tenant, file, Ct);
    }

    [Fact]
    public async Task Neither_another_member_nor_a_new_period_of_the_same_member_can_resume_a_grant()
    {
        var tools = LocalVideoSanitizerTests.Tools();
        var bytes = await LocalVideoSanitizerTests.PatternAsync(tools, audio: false);
        using var host = WithVideo(tools);
        using var owner = Client(host);
        var tenant = await EnableAsync(host, owner, "Reserva personal");
        using var registration = Client(host);
        var account = await AccountJourney.RegisterAsync(host, registration, Ct);
        using var actor = Client(host);
        var memberId = await JoinAsync(actor);
        var key = Guid.NewGuid();
        var grant = await ReserveAsync(actor, key, bytes.Length);
        await DenyUploadAsync(owner, grant, bytes);
        using var sent = await UploadAsync(actor, grant, bytes);
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);

        var member = await owner.GetFromJsonAsync<JsonElement>($"/api/users/{memberId}", Ct);
        using var removed = await owner.DeleteAsync($"/api/users/{memberId}?version={member.GetProperty("version").GetUInt32()}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var returning = Client(host);
        Assert.Equal(memberId, await JoinAsync(returning));
        await DenyUploadAsync(returning, grant, bytes);
        using var replay = await RequestGrantAsync(returning, key, bytes.Length);
        Assert.Equal(HttpStatusCode.NotFound, replay.StatusCode);
        Assert.NotEqual(grant, await ReserveAsync(returning, Guid.NewGuid(), bytes.Length));

        async Task<Guid> JoinAsync(HttpClient client)
        {
            var (_, id) = await MembershipInvitation.InviteAsync(factory, owner, tenant, account.Email.Value, [], Ct);
            await MembershipInvitation.AcceptByLoginAsync(factory, client, account.Email.Value, Ct);
            await AccountJourney.AuthorizeAsync(client, "business", Ct, tenant);
            return id;
        }
    }

    [Theory]
    [InlineData("webm", "video/webm")]
    [InlineData("mov", "video/quicktime")]
    public async Task Another_recording_format_is_kept_with_the_grant_and_ends_as_mp4(string container, string mediaType)
    {
        var tools = LocalVideoSanitizerTests.Tools();
        var bytes = await LocalVideoSanitizerTests.PatternAsync(tools, audio: false, container);
        using var host = WithVideo(tools);
        using var client = Client(host);
        await EnableAsync(host, client, "Formato " + container);
        var key = Guid.NewGuid();
        var grant = await ReserveAsync(client, key, bytes.Length, mediaType);
        Assert.Equal(grant, await ReserveAsync(client, key, bytes.Length, mediaType));
        using var mixed = await RequestGrantAsync(client, Guid.NewGuid(), bytes.Length, grant);
        Assert.Equal(HttpStatusCode.NotFound, mixed.StatusCode);
        using var unknown = await RequestGrantAsync(client, Guid.NewGuid(), bytes.Length, mediaType: "video/x-matroska");
        Assert.Equal(HttpStatusCode.Conflict, unknown.StatusCode);
        using var block = await UploadAsync(client, grant, bytes);
        Assert.Equal(HttpStatusCode.NoContent, block.StatusCode);
        await CompleteAsync(client, grant);
        var path = $"{Requests}/{await CreateOnceAsync(client, grant)}";
        var detail = await client.GetFromJsonAsync<JsonElement>(path, Ct);
        var capture = Assert.Single(detail.GetProperty("captures").EnumerateArray());
        await AssertPlaybackAsync(client, $"{path}/captures/{capture.GetProperty("fileId").GetGuid()}");
    }

    [Fact]
    public async Task Platform_video_limits_change_new_grants_without_replacing_the_classification_budget()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var host = isolated.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.UseSetting("Files:VideoToolDirectory", LocalVideoSanitizerTests.Tools());
            SignalQueue.Install(builder, TimeSpan.Zero, typeof(DeleteStoredFiles));
        });
        using var admin = Client(host);
        using var member = Client(host);
        await HelpdeskSettingsPersistenceTests.AuthorizeAsync(host, admin, PlatformPermissions.Settings.Manage);
        await EnableAsync(host, member, "Videos y topes");
        const string settings = "/api/platform/helpdesk/settings";
        const int mib = 1024 * 1024;
        var initial = (await admin.GetFromJsonAsync<HelpdeskSettingsResponse>(settings, Ct))!;
        Assert.Equal((100 * mib, 300, 10), (initial.VideoMaxBytes, initial.VideoMaxDurationSeconds, initial.VideoGrantsPerHour));
        var daily = new Money(2m, CurrencyCode.Create(initial.ClassificationCurrency!).Value);
        var original = new UpdateHelpdeskSettingsRequest(10, 5, 5, 90, 365, initial.Version, "Presupuesto de prueba",
            DailyClassificationBudget: daily);
        using var budget = await admin.PutAsJsonAsync(settings, original, HelpdeskSettingsPersistenceTests.BudgetJson, Ct);
        budget.EnsureSuccessStatusCode();
        var current = (await budget.Content.ReadFromJsonAsync<HelpdeskSettingsResponse>(HelpdeskSettingsPersistenceTests.BudgetJson, Ct))!;
        var change = original with
        {
            Version = current.Version,
            DailyClassificationBudget = null,
            Reason = "Limitar videos de prueba",
            VideoMaxBytes = mib,
            VideoMaxDurationSeconds = 60,
            VideoGrantsPerHour = 1,
        };
        using var invalid = await admin.PutAsJsonAsync(settings, change with { VideoMaxDurationSeconds = 61 }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var saved = await admin.PutAsJsonAsync(settings, change, Ct);
        saved.EnsureSuccessStatusCode();
        var result = (await saved.Content.ReadFromJsonAsync<HelpdeskSettingsResponse>(HelpdeskSettingsPersistenceTests.BudgetJson, Ct))!;
        Assert.Equal(daily, result.DailyClassificationBudget);
        Assert.Equal((mib, 60, 1), (result.VideoMaxBytes, result.VideoMaxDurationSeconds, result.VideoGrantsPerHour));
        var limits = await member.GetFromJsonAsync<JsonElement>(Base + "/limits", Ct);
        Assert.False(limits.TryGetProperty("dailyClassificationBudget", out _));
        Assert.Equal(mib, limits.GetProperty("video").GetProperty("maxBytes").GetInt32());
        Assert.Equal(60, limits.GetProperty("video").GetProperty("maxDurationSeconds").GetInt32());
        using var large = await RequestGrantAsync(member, Guid.NewGuid(), mib + 1);
        Assert.Equal(HttpStatusCode.Conflict, large.StatusCode);
        var key = Guid.NewGuid();
        var accepted = await ReserveAsync(member, key, mib);
        Assert.Equal(accepted, await ReserveAsync(member, key, mib));
        using var excess = await RequestGrantAsync(member, Guid.NewGuid(), 1024);
        Assert.Equal(HttpStatusCode.TooManyRequests, excess.StatusCode);
    }

    private WebApplicationFactory<Program> WithVideo(string directory) => factory.WithWebHostBuilder(builder =>
    {
        HelpdeskTestHost.Configure(builder, syncWorker: false);
        builder.UseSetting("Files:VideoToolDirectory", directory);
        SignalQueue.Install(builder, TimeSpan.Zero, typeof(DeleteStoredFiles));
    });

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<Guid> EnableAsync(WebApplicationFactory<Program> host, HttpClient client, string name) =>
        await HelpdeskRequestPersistenceTests.EnableAsync(host, client, await AccountJourney.RegisterAsync(host, client, Ct), name);

    private static async Task<HttpResponseMessage> RequestGrantAsync(HttpClient client, Guid key, int byteLength, Guid? previousGrantId = null,
        string mediaType = "video/mp4")
    {
        using var post = new HttpRequestMessage(HttpMethod.Post, Videos);
        post.Headers.Add("Idempotency-Key", key.ToString("D"));
        post.Content = JsonContent.Create(new { byteLength, mediaType, previousGrantId });
        return await client.SendAsync(post, Ct);
    }

    private static async Task<Guid> ReserveAsync(HttpClient client, Guid key, int size, string mediaType = "video/mp4")
    {
        using var result = await RequestGrantAsync(client, key, size, mediaType: mediaType);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var grant = await result.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.False(grant.GetProperty("completed").GetBoolean());
        return grant.GetProperty("grantId").GetGuid();
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, Guid grant, byte[] bytes)
    {
        using var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new("application/octet-stream");
        return await client.PutAsync($"{Videos}/{grant}/blocks/0", part, Ct);
    }

    private static async Task DenyUploadAsync(HttpClient client, Guid grant, byte[] bytes)
    {
        using var renewal = await RequestGrantAsync(client, Guid.NewGuid(), bytes.Length, grant);
        Assert.Equal(HttpStatusCode.NotFound, renewal.StatusCode);
        using var block = await UploadAsync(client, grant, bytes);
        Assert.Equal(HttpStatusCode.NotFound, block.StatusCode);
        using var complete = await client.PostAsync($"{Videos}/{grant}/complete", null, Ct);
        Assert.Equal(HttpStatusCode.NotFound, complete.StatusCode);
    }

    private static async Task CompleteAsync(HttpClient client, Guid grant)
    {
        using var result = await client.PostAsync($"{Videos}/{grant}/complete", null, Ct);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var receipt = await result.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(receipt.GetProperty("completed").GetBoolean());
        Assert.Equal(grant, receipt.GetProperty("grantId").GetGuid());
    }

    private static async Task<HttpResponseMessage> SubmitAsync(HttpClient client, Guid key, Guid grant)
    {
        using var post = new HttpRequestMessage(HttpMethod.Post, Requests);
        post.Headers.Add("Idempotency-Key", key.ToString("D"));
        post.Content = new MultipartFormDataContent
        {
            { new StringContent("Problem"), "type" },
            { new StringContent("Private"), "visibility" },
            { new StringContent("Video reservado"), "title" },
            { new StringContent("Patrón de color sintético"), "description" },
            { new StringContent(grant.ToString("D")), "videoGrantId" },
        };
        return await client.SendAsync(post, Ct);
    }

    private static async Task<Guid> CreateOnceAsync(HttpClient client, Guid grant)
    {
        var key = Guid.NewGuid();
        using var created = await SubmitAsync(client, key, grant);
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        using var replay = await SubmitAsync(client, key, grant);
        Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
        Assert.Equal(id, (await replay.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
        using var changed = await SubmitAsync(client, key, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, changed.StatusCode);
        using var reused = await SubmitAsync(client, Guid.NewGuid(), grant);
        Assert.Equal(HttpStatusCode.NotFound, reused.StatusCode);
        var list = await client.GetFromJsonAsync<JsonElement>(Base + "/own-requests", Ct);
        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
        return id;
    }
}
