using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Transporte del comprobante entre el permiso y cada entrega HTTP, con autorización simulada.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskVideoResultsTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    [Theory]
    [InlineData("organization")]
    [InlineData("platform")]
    public async Task Receipt_stays_on_its_capture_and_each_range_reopens_with_current_access(string access)
    {
        using var scope = factory.Services.CreateScope();
        var service = new Playback();
        var path = $"/api/{access}/helpdesk/requests/{service.Request}/captures/{service.File}";
        var issue = Controller(scope.ServiceProvider, path + "/playback", HttpMethods.Post);
        var issued = await issue.IssueVideoAsync(service, service.Request, service.File, Lifetime, Ct);
        Assert.IsType<NoContentResult>(issued);
        Assert.Equal("no-store", issue.Response.Headers.CacheControl.ToString());
        var cookie = Assert.Single(issue.Response.Headers.SetCookie);
        Assert.NotNull(cookie);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", cookie, StringComparison.OrdinalIgnoreCase);
        var jar = new System.Net.CookieContainer();
        var url = new Uri("https://localhost/prefix" + path);
        jar.SetCookies(new Uri(url + "/playback"), cookie);
        Assert.Empty(jar.GetCookieHeader(new Uri(url, Guid.CreateVersion7().ToString())));
        var credentials = jar.GetCookieHeader(url);
        Assert.NotEmpty(credentials);

        var first = Controller(scope.ServiceProvider, path, HttpMethods.Get);
        first.Request.Headers.Cookie = credentials;
        first.Request.Headers.Range = "bytes=2-4";
        await using var output = new MemoryStream();
        first.Response.Body = output;
        var result = await first.OpenVideoAsync(service, service.Request, service.File, Ct);
        var stream = Assert.IsType<FileStreamResult>(result);
        var executor = new FileStreamResultExecutor(NullLoggerFactory.Instance);
        await executor.ExecuteAsync(new ActionContext(first.HttpContext, new RouteData(), new ActionDescriptor()), stream);
        Assert.Equal(206, first.Response.StatusCode);
        Assert.Equal("bytes 2-4/6", first.Response.Headers.ContentRange.ToString());
        Assert.Equal("no-store", first.Response.Headers.CacheControl.ToString());
        Assert.Equal("cde"u8.ToArray(), output.ToArray());

        service.Allowed = false;
        var next = Controller(scope.ServiceProvider, path, HttpMethods.Get);
        next.Request.Headers.Cookie = credentials;
        next.Request.Headers.Range = "bytes=5-";
        var denied = await next.OpenVideoAsync(service, service.Request, service.File, Ct);
        Assert.Equal(404, Assert.IsType<ObjectResult>(denied).StatusCode);
        Assert.Equal(2, service.Reads);
        Assert.Equal(0, next.Response.Headers.SetCookie.Count);
    }

    [Fact]
    public async Task Proof_in_the_query_is_not_a_credential_and_a_refusal_does_not_issue_a_cookie()
    {
        using var scope = factory.Services.CreateScope();
        var service = new Playback();
        var path = $"/api/organization/helpdesk/requests/{service.Request}/captures/{service.File}";
        var get = Controller(scope.ServiceProvider, path, HttpMethods.Get);
        get.Request.QueryString = new QueryString("?proof=synthetic");
        var denied = await get.OpenVideoAsync(service, service.Request, service.File, Ct);
        Assert.Equal(404, Assert.IsType<ObjectResult>(denied).StatusCode);
        service.Allowed = false;
        var issue = Controller(scope.ServiceProvider, path + "/playback", HttpMethods.Post);
        var refused = await issue.IssueVideoAsync(service, service.Request, service.File, Lifetime, Ct);
        Assert.Equal(404, Assert.IsType<ObjectResult>(refused).StatusCode);
        Assert.Equal(0, issue.Response.Headers.SetCookie.Count);
    }

    private static Probe Controller(IServiceProvider services, string path, string method)
    {
        var http = new DefaultHttpContext { RequestServices = services, RequestAborted = Ct };
        http.Request.Method = method;
        http.Request.Scheme = "https";
        http.Request.PathBase = "/prefix";
        http.Request.Path = path;
        return new Probe { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    private sealed class Probe : ControllerBase;

    private sealed class Playback : IHelpdeskVideoPlaybackService
    {
        public Guid Request { get; } = Guid.CreateVersion7();
        public Guid File { get; } = Guid.CreateVersion7();
        public bool Allowed { get; set; } = true;
        public int Reads { get; private set; }

        public Task<Result<HelpdeskVideoReceipt>> IssueAsync(Guid requestId, Guid fileId, TimeSpan lifetime, CancellationToken ct)
        {
            Assert.Equal((Request, File, Lifetime), (requestId, fileId, lifetime));
            return Task.FromResult<Result<HelpdeskVideoReceipt>>(Allowed
                ? new HelpdeskVideoReceipt("synthetic", TimeProvider.System.GetUtcNow().Add(lifetime).UtcDateTime)
                : HelpdeskRequestErrors.NotFound);
        }

        public Task<Result<StoredFileResponse>> OpenAsync(Guid requestId, Guid fileId, string proof, CancellationToken ct)
        {
            Reads++;
            Assert.Equal((Request, File), (requestId, fileId));
            return Task.FromResult<Result<StoredFileResponse>>(Allowed && proof == "synthetic"
                ? new StoredFileResponse(new MemoryStream("abcdef"u8.ToArray()), FileMediaTypes.VideoMp4, "video.mp4",
                    StoredFileDelivery.InlineWithRanges)
                : HelpdeskRequestErrors.NotFound);
        }
    }
}
