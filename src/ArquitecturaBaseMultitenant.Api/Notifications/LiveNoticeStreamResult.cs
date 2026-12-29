using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ArquitecturaBaseMultitenant.Api.Notifications;

/// <summary>Entrega invalidaciones sin guardar datos de negocio ni mantener un scope de base abierto durante la espera.</summary>
internal sealed class LiveNoticeStreamResult(ILiveNoticeService notices) : IActionResult
{
    internal const string MediaType = "text/event-stream";
    private const string Resync = "event: resync\ndata: {}\n\n";
    private static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(30);
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public async Task ExecuteResultAsync(ActionContext action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var context = action.HttpContext;
        var services = context.RequestServices;
        var ct = context.RequestAborted;
        var viewer = LiveNoticeViewer.Read(context, services.GetRequiredService<ICurrentUser>(),
            services.GetRequiredService<ITenantContext>());
        var authorizer = services.GetRequiredService<LiveNoticeStreamAuthorizer>();
        if (viewer is null || await authorizer.CheckAsync(viewer, null, ct) == LiveNoticeAuthorization.Closed)
        {
            var problem = ProblemDetailsMapper.FromError(Error.Unauthorized(ApiErrorCodes.Unauthorized,
                "Authentication is required."), services.GetRequiredService<ProblemDetailsFactory>(), context);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await services.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = problem,
            });
            return;
        }

        try
        {
            await using var subscription = await notices.SubscribeAsync(viewer.Addresses);
            var connected = await subscription.EnsureConnectedAsync(ct);
            context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
            context.Response.ContentType = MediaType;
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["X-Accel-Buffering"] = "no";
            await StreamAsync(context, viewer, subscription, authorizer, services.GetRequiredService<TimeProvider>(), connected, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // La pestaña cerró la conexión o cambió el acceso.
        }
    }

    private static async Task StreamAsync(HttpContext context, LiveNoticeViewer viewer,
        ILiveNoticeSubscription subscription, LiveNoticeStreamAuthorizer authorizer, TimeProvider clock,
        bool connected, CancellationToken ct)
    {
        using var loop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            var timer = Task.Delay(Heartbeat, clock, loop.Token);
            var pending = subscription.Deliveries.WaitToReadAsync(loop.Token).AsTask();
            await WriteAsync(context, ": connected\n\n", loop.Token);
            while (!loop.IsCancellationRequested)
            {
                await Task.WhenAny(timer, pending);
                if (subscription.TakeOverflow())
                {
                    return;
                }

                if (timer.IsCompleted)
                {
                    if (await authorizer.CheckAsync(viewer, null, loop.Token) == LiveNoticeAuthorization.Closed)
                    {
                        return;
                    }

                    var ready = await subscription.EnsureConnectedAsync(loop.Token);
                    if (ready && (!connected || subscription.ConnectionHadGap))
                    {
                        // La reconexión del cliente vuelve a leer las consultas activas después de recuperar Redis.
                        return;
                    }

                    connected = ready;
                    await WriteAsync(context, connected ? ": heartbeat\n\n" : Resync, loop.Token);
                    timer = Task.Delay(Heartbeat, clock, loop.Token);
                }

                if (pending.IsCompleted)
                {
                    if (!await pending)
                    {
                        return;
                    }

                    if (subscription.Deliveries.TryRead(out var delivery)
                        && !await DeliverAsync(context, viewer, authorizer, delivery, loop.Token))
                    {
                        return;
                    }

                    pending = subscription.Deliveries.WaitToReadAsync(loop.Token).AsTask();
                }
            }
        }
        finally
        {
            // Cancela la espera que perdió el último WhenAny.
            await loop.CancelAsync();
        }
    }

    private static async Task<bool> DeliverAsync(HttpContext context, LiveNoticeViewer viewer,
        LiveNoticeStreamAuthorizer authorizer, LiveNoticeDelivery delivery, CancellationToken ct)
    {
        var permission = await authorizer.CheckAsync(viewer, delivery, ct);
        if (permission == LiveNoticeAuthorization.Allowed)
        {
            var notice = delivery.Notice;
            var data = JsonSerializer.Serialize(new WireNotice(PublicTopic(notice.Kind), notice.Id, notice.CompanyId), Wire);
            await WriteAsync(context, $"event: notice\ndata: {data}\n\n", ct);
        }

        return permission != LiveNoticeAuthorization.Closed;
    }

    private static async Task WriteAsync(HttpContext context, string value, CancellationToken ct)
    {
        await context.Response.WriteAsync(value, ct);
        await context.Response.Body.FlushAsync(ct);
    }

    private static string PublicTopic(LiveNoticeKind kind) => kind switch
    {
        LiveNoticeKind.WhatsAppCustomers or LiveNoticeKind.WhatsAppInternal
            or LiveNoticeKind.WhatsAppPlatform or LiveNoticeKind.WhatsAppPersonal => "whatsapp",
        LiveNoticeKind.Assistant => "assistant",
        LiveNoticeKind.Forms => "forms",
        LiveNoticeKind.FormDocumentChanged => "form-documents",
        LiveNoticeKind.Helpdesk => "helpdesk",
        _ => "notifications",
    };

    private sealed record WireNotice(string Topic, Guid Id, Guid? CompanyId);
}
