using System.Security.Claims;
using System.Text;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Filters;
using ArquitecturaBaseMultitenant.Api.RequestContext;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Api;

public sealed class UploadSlotCancellationTests
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(UploadEnd.LeaseLost)]
    [InlineData(UploadEnd.Disconnected)]
    [InlineData(UploadEnd.BodyTimeout)]
    [InlineData(UploadEnd.RequestTimeout)]
    [InlineData(UploadEnd.Completed)]
    public async Task Multipart_read_releases_the_reservations_and_request_buffer(UploadEnd end)
    {
        using var lost = new CancellationTokenSource();
        using var aborted = new CancellationTokenSource();
        var slot = new ExclusiveSlot(lost.Token);
        var clock = new FakeTimeProvider();
        var options = Options.Create(new WhatsAppChatUploadOptions { ConcurrencyLimit = 1, QueueLimit = 0 });
        var http = new DefaultHttpContext
        {
            RequestAborted = aborted.Token,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString("D"))], "Test")),
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvcCore();
        services.AddSingleton<ICurrentUser>(new CurrentUser(new HttpContextAccessor { HttpContext = http }));
        services.AddSingleton<ITenantContext>(new TenantContext());
        services.AddSingleton<IExclusiveSlots>(slot);
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton(options);
        services.AddSingleton<WhatsAppChatUploadQueue>();
        await using var provider = services.BuildServiceProvider();
        http.RequestServices = provider;
        if (end == UploadEnd.RequestTimeout)
            http.Features.Set<IHttpRequestTimeoutFeature>(new RequestTimeout(aborted.Token));

        await using var input = new MultipartBody();
        // Fuerza un archivo temporal con pocos bytes y usa la limpieza HTTP de EnableBuffering.
        var response = new CompletingResponse();
        http.Features.Set<IHttpResponseFeature>(response);
        http.Request.ContentType = "multipart/form-data; boundary=sample";
        http.Request.Body = input;
        http.Request.EnableBuffering(bufferThreshold: 1);
        await using var buffer = Assert.IsType<FileBufferingReadStream>(http.Request.Body);
        var context = new ResourceExecutingContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), [], []);
        var saves = 0;
        var pipeline = new WhatsAppChatUploadSlotAttribute().OnResourceExecutionAsync(context, () =>
        {
            saves++;
            Assert.Equal(4, Assert.Single(http.Request.Form.Files).Length);
            Assert.Equal(0, slot.Releases);
            return Task.FromResult(new ResourceExecutedContext(context, []));
        });
        await input.WaitForReadAsync().WaitAsync(Guard, Ct);
        var tempFile = Assert.IsType<string>(buffer.TempFileName);
        Assert.True(File.Exists(tempFile));
        switch (end)
        {
            case UploadEnd.LeaseLost: await lost.CancelAsync(); break;
            case UploadEnd.Disconnected:
            case UploadEnd.RequestTimeout: await aborted.CancelAsync(); break;
            case UploadEnd.BodyTimeout: clock.Advance(options.Value.BodyTimeout); break;
        }
        input.Release();

        if (end == UploadEnd.RequestTimeout)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pipeline.WaitAsync(Guard, Ct));
        else
            await pipeline.WaitAsync(Guard, Ct);

        await response.CompleteAsync();
        Assert.False(File.Exists(tempFile));
        Assert.Equal(1, slot.Releases);
        using var available = await provider.GetRequiredService<WhatsAppChatUploadQueue>().TryAcquireAsync(Guid.Empty, Ct);
        Assert.NotNull(available);
        Assert.Equal(end == UploadEnd.Completed ? 1 : 0, saves);
        Assert.Equal(end != UploadEnd.Completed, input.ReadCanceled);
        Assert.Equal(end == UploadEnd.LeaseLost, slot.IsLeaseLost);

        switch (end)
        {
            case UploadEnd.LeaseLost:
                AssertProblem(context, 429, WhatsAppErrors.ChatUploadBusyCode);
                Assert.Equal("1", http.Response.Headers.RetryAfter.ToString());
                Assert.False(http.RequestAborted.IsCancellationRequested);
                break;
            case UploadEnd.Disconnected: Assert.IsType<EmptyResult>(context.Result); break;
            case UploadEnd.BodyTimeout: AssertProblem(context, 400, WhatsAppErrors.ChatUploadTimedOutCode); break;
            default: Assert.Null(context.Result); break;
        }
    }

    private static void AssertProblem(ResourceExecutingContext context, int status, string code)
    {
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(status, result.StatusCode);
        Assert.Equal(code, Assert.IsType<ProblemDetails>(result.Value).Extensions["code"]);
    }

    public enum UploadEnd { LeaseLost, Disconnected, BodyTimeout, RequestTimeout, Completed }

    private sealed class RequestTimeout(CancellationToken token) : IHttpRequestTimeoutFeature
    {
        public CancellationToken RequestTimeoutToken => token;
        public void DisableTimeout() { }
    }

    private sealed class ExclusiveSlot(CancellationToken lost) : IExclusiveSlots, IExclusiveSlot
    {
        public int Releases { get; private set; }
        public bool IsLeaseLost => lost.IsCancellationRequested;
        public CancellationToken LeaseLost => lost;

        public Task<IExclusiveSlot?> TryTakeAsync(string scope, Guid holderId, CancellationToken cancellationToken) =>
            Task.FromResult<IExclusiveSlot?>(this);

        public ValueTask DisposeAsync()
        {
            Releases++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class CompletingResponse : HttpResponseFeature
    {
        private readonly Stack<(Func<object, Task> Callback, object State)> _completed = new();

        public override void OnCompleted(Func<object, Task> callback, object state) => _completed.Push((callback, state));

        public async Task CompleteAsync()
        {
            while (_completed.TryPop(out var entry)) await entry.Callback(entry.State);
        }
    }

    private sealed class MultipartBody() : MemoryStream(Encoding.ASCII.GetBytes(
        "--sample\r\nContent-Disposition: form-data; name=\"file\"; filename=\"sample.txt\"\r\n\r\ntest\r\n--sample--\r\n"))
    {
        private readonly TaskCompletionSource _reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _continue = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override bool CanSeek => false;
        public bool ReadCanceled { get; private set; }
        public Task WaitForReadAsync() => _reading.Task;
        public void Release() => _continue.TrySetResult();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position == 0) return await base.ReadAsync(buffer[..Math.Min(32, buffer.Length)], cancellationToken);
            _reading.TrySetResult();
            try
            {
                await _continue.Task.WaitAsync(cancellationToken);
                return await base.ReadAsync(buffer, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                ReadCanceled = true;
                throw;
            }
        }
    }
}
