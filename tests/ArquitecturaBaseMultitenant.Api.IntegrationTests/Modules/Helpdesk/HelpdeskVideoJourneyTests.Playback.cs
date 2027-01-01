using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Prueba el acceso por tramos de la organización y la lectura auditada desde Plataforma.</summary>
public sealed partial class HelpdeskVideoJourneyTests
{
    private static async Task AssertPlaybackAsync(HttpClient client, string path)
    {
        using var direct = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, direct.StatusCode);
        await DenyRangeAsync(client, path, HttpStatusCode.NotFound);
        using var issued = await client.PostAsync(path + "/playback", null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, issued.StatusCode);
        using var thumbnail = await client.GetAsync(path + "?variant=Thumbnail", Ct);
        Assert.Equal(HttpStatusCode.NotFound, thumbnail.StatusCode);
        using var head = await RangeAsync(client, path, 0, 15);
        Assert.Equal(HttpStatusCode.PartialContent, head.StatusCode);
        Assert.True(head.Headers.CacheControl?.NoStore);
        Assert.Equal("video/mp4", head.Content.Headers.ContentType?.MediaType);
        Assert.Equal("inline", head.Content.Headers.ContentDisposition?.DispositionType);
        var range = head.Content.Headers.ContentRange;
        Assert.NotNull(range);
        Assert.Equal(0L, range.From);
        Assert.Equal(15L, range.To);
        var length = range.Length.GetValueOrDefault();
        Assert.True(length > 32);
        var bytes = await head.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal(16, bytes.Length);
        Assert.Equal("ftyp"u8.ToArray(), bytes[4..8]);
        using var pastEnd = await RangeAsync(client, path, length, length + 1);
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, pastEnd.StatusCode);
        Assert.Empty(await pastEnd.Content.ReadAsByteArrayAsync(Ct));
    }

    private static async Task<HttpResponseMessage> RangeAsync(HttpClient client, string path, long start, long end)
    {
        using var get = new HttpRequestMessage(HttpMethod.Get, path);
        get.Headers.Range = new(start, end);
        return await client.SendAsync(get, Ct);
    }

    private static async Task DenyRangeAsync(HttpClient client, string path, HttpStatusCode expected)
    {
        using var denied = await RangeAsync(client, path, 16, 31);
        Assert.Equal(expected, denied.StatusCode);
        Assert.Null(denied.Content.Headers.ContentRange);
        Assert.NotEqual("video/mp4", denied.Content.Headers.ContentType?.MediaType);
    }

    private static async Task ResolveAndPublishAsync(IServiceProvider root, Guid tenant, Guid request)
    {
        await using var scope = HelpdeskPermissionChange.Open(root, tenant);
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var row = await services.GetRequiredService<IHelpdeskSyncRepository>().LockAsync(request, token);
            Assert.NotNull(row);
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var key = request.ToString("N")[^14..];
            Assert.True(row.LinkTicket(key, "SOP-" + key, now));
            Assert.True(row.ApplyStatus(HelpdeskRequestStatus.Resolved, now));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
        Assert.True((await services.GetRequiredService<IHelpdeskInboxService>().PublishAsync(request, Ct)).IsSuccess);
    }

    private static async Task AssertPlatformRevocationAsync(WebApplicationFactory<Program> host, Guid tenant, Guid request, Guid file)
    {
        using var client = Client(host);
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.Helpdesk.Read], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        var path = $"/api/platform/helpdesk/requests/{request}";
        var detail = await client.GetFromJsonAsync<JsonElement>(path, Ct);
        var capture = Assert.Single(detail.GetProperty("captures").EnumerateArray());
        Assert.True(capture.GetProperty("isVideo").GetBoolean());
        Assert.Equal(file, capture.GetProperty("fileId").GetGuid());
        var video = $"{path}/captures/{file}";
        using var issued = await client.PostAsync(video + "/playback", null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, issued.StatusCode);
        using var first = await RangeAsync(client, video, 0, 15);
        Assert.Equal(HttpStatusCode.PartialContent, first.StatusCode);
        Assert.Equal(16, (await first.Content.ReadAsByteArrayAsync(Ct)).Length);

        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.Settings.Manage], Ct);
        await DenyRangeAsync(client, video, HttpStatusCode.Forbidden);
        using var refused = await client.PostAsync(video + "/playback", null, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        var events = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<SecurityEvent>()
            .Where(row => row.ActorId == account.UserId && row.TargetTenantId == tenant)
            .Select(row => row.Changes).ToArrayAsync(Ct);
        Assert.Equal(2, events.Count(entry => entry.Contains("helpdeskVideo", StringComparison.Ordinal)));
        Assert.All(events, entry => Assert.DoesNotContain("Video reservado", entry));
    }
}
