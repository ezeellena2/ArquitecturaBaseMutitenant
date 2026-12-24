using Microsoft.Extensions.Options;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant;

internal sealed class AssistantStreamResult(AssistantTurnAdmission admission) : IActionResult, IIdempotentReferencedResult
{
    public IdempotentReference Reference => admission.Reference;
    public async Task ExecuteResultAsync(ActionContext context)
    {
        var http = context.HttpContext;
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Accel-Buffering"] = "no";
        http.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        try { await TypedResults.ServerSentEvents(FramesAsync(http, http.RequestAborted)).ExecuteAsync(http); }
        catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested) { }
        // Disconnect ends this reader only. No Stop call and no worker lifetime linked to RequestAborted.
    }
    private async IAsyncEnumerable<SseItem<JsonElement>> FramesAsync(HttpContext http, [EnumeratorCancellation] CancellationToken ct)
    {
        var service = http.RequestServices.GetRequiredService<IAssistantTurnService>();
        var notifier = http.RequestServices.GetService<IAssistantTurnNotifier>();
        var clock = http.RequestServices.GetRequiredService<TimeProvider>();
        var options = http.RequestServices.GetRequiredService<IOptions<AssistantOptions>>().Value;
        var operations = http.RequestServices.GetService<IAssistantOperationsReader>();
        var turnTimeout = operations is null ? options.TurnTimeout
            : TimeSpan.FromSeconds((await operations.ReadAsync(ct)).TurnTimeoutSeconds);
        var lastHeartbeat = clock.GetTimestamp();
        long? started = lastHeartbeat;
        var sequence = -1;
        var queue = new AssistantStreamQueue(admission.TurnId, http.RequestServices.GetRequiredService<IAssistantTurnQueueService>());
        await using var subscription = notifier is null ? null : await notifier.SubscribeUpdatesAsync(admission.TurnId, ct);
        while (!ct.IsCancellationRequested)
        {
            // Una lectura al plazo recupera una última señal perdida. La espera en cola puede superar ese plazo.
            if (started is { } since && clock.GetElapsedTime(since) >= turnTimeout + options.FinalizationTimeout)
                started = null;
            var read = await service.ReadAsync(admission.TurnId, sequence, ct);
            if (read.IsFailure)
            {
                var data = new AssistantErrorEventResponse(admission.TurnId, read.Error.Code, http.TraceIdentifier, null, AssistantFailedStatus.Failed);
                yield return new SseItem<JsonElement>(AssistantTurnJson.Frame("error", sequence + 1, data).Data, "error")
                { EventId = admission.TurnId.ToString("D") + ":" + ArquitecturaBaseMultitenant.Application.Common.Formatting.VersionWireFormatter.Format(sequence + 1) };
                await http.Response.Body.FlushAsync(ct);
                yield break;
            }
            // Every emitted frame has just passed authorization and privacy, even when a batch contains many events.
            if (read.Value.Frames.Count > 0)
            {
                foreach (var frame in read.Value.Frames)
                {
                    if (ct.IsCancellationRequested) yield break;
                    sequence = frame.Sequence;
                    yield return new SseItem<JsonElement>(frame.Data, frame.Event)
                    { EventId = admission.TurnId.ToString("D") + ":" + ArquitecturaBaseMultitenant.Application.Common.Formatting.VersionWireFormatter.Format(sequence) };
                    await http.Response.Body.FlushAsync(ct);
                    lastHeartbeat = clock.GetTimestamp();
                    if (frame.Event is "done" or "error") yield break;
                }
            }
            if (read.Value.Terminal) yield break;
            // KAN-708: mientras espera su lugar, la consulta dice cuántas tiene antes; y avisa una vez cuando deja de esperar.
            if (await queue.NextAsync(ct) is { } waiting)
            {
                yield return new SseItem<JsonElement>(AssistantTurnJson.Frame("queue", sequence, waiting).Data, "queue");
                await http.Response.Body.FlushAsync(ct);
                lastHeartbeat = clock.GetTimestamp();
            }
            lastHeartbeat = await WaitForUpdateAsync(http, subscription, clock, options, turnTimeout, started, lastHeartbeat, ct);
        }
    }

    // Un latido mantiene abierta la conexión HTTP. Con Redis disponible no provoca lecturas de PostgreSQL.
    private static async Task<long> WaitForUpdateAsync(HttpContext http, IAssistantTurnSignalSubscription? subscription,
        TimeProvider clock, AssistantOptions options, TimeSpan turnTimeout, long? started, long lastHeartbeat, CancellationToken ct)
    {
        while (true)
        {
            var wait = options.StreamHeartbeatInterval - clock.GetElapsedTime(lastHeartbeat);
            if (started is { } since)
            {
                var remaining = turnTimeout + options.FinalizationTimeout - clock.GetElapsedTime(since);
                if (remaining <= TimeSpan.Zero) return lastHeartbeat;
                if (wait > remaining) wait = remaining;
            }
            if (wait > TimeSpan.Zero)
            {
                if (subscription is null) await Task.Delay(wait, clock, ct);
                else if (await subscription.WaitAsync(wait, ct)) return lastHeartbeat;
            }
            await http.Response.WriteAsync(": heartbeat\n\n", ct);
            await http.Response.Body.FlushAsync(ct);
            lastHeartbeat = clock.GetTimestamp();
            if (subscription is null || subscription.RemoteUnavailable) return lastHeartbeat;
        }
    }
}
/// <summary>
/// KAN-708: el estado de espera de la consulta en el stream. Lo pregunta mientras la consulta está pendiente y devuelve el
/// evento solo cuando cambia: al empezar a esperar, cuando cambia cuántas tiene antes y, una vez, cuando deja de esperar. Que
/// no espere ahora no es que terminó: una consulta en curso puede volver a pendiente (su copia se cayó y otra tomó su lugar),
/// así que sigue preguntando mientras el stream no ve el final; solo deja de preguntar si la consulta ya no se puede leer.
/// </summary>
internal sealed class AssistantStreamQueue(Guid turnId, IAssistantTurnQueueService service)
{
    private bool _done;
    private AssistantQueueEventResponse? _shown;

    public async Task<AssistantQueueEventResponse?> NextAsync(CancellationToken ct)
    {
        if (_done) return null;
        var read = await service.ReadAsync(turnId, ct);
        if (read.IsFailure) _done = true;
        var current = read.IsSuccess ? read.Value : null;
        var waiting = current is { Waiting: true };
        if (waiting && current != _shown) return _shown = current;
        if (waiting || _shown is null) return null;
        _shown = null;
        return new AssistantQueueEventResponse(turnId, false, 0);
    }
}

internal static class AssistantStreamResults
{
    internal static IActionResult ToStreamResult(this Result<AssistantTurnAdmission> result, ControllerBase controller) =>
        result.IsFailure ? result.ToActionResult(controller) : new AssistantStreamResult(result.Value);
}
