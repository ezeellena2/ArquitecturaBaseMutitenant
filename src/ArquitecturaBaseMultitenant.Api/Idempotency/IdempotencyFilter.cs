using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.Idempotency;

/// <summary>Reserva antes del model binding y guarda el resultado solo cuando la acción terminó.</summary>
public sealed class IdempotencyFilter(
    IIdempotencyStore store,
    ICurrentUser currentUser,
    ITenantContext tenantContext,
    IPublicSiteContext publicSiteContext) : IAsyncResourceFilter, IAsyncResultFilter
{
    internal const string KeyItemName = "Idempotency.Key";

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var httpContext = context.HttpContext;
        var request = httpContext.Request;
        if (!Guid.TryParse(request.Headers["Idempotency-Key"], out var key) || key == Guid.Empty)
        {
            context.Result = Problem(httpContext, ErrorType.Validation,
                ApiErrorCodes.IdempotencyKeyRequired, StatusCodes.Status400BadRequest);
            return;
        }
        httpContext.Items[KeyItemName] = key;

        if (context.ActionDescriptor.EndpointMetadata.OfType<IdempotentAttribute>().SingleOrDefault()?.Mode
            is IdempotencyMode.DurableReference or IdempotencyMode.DurableStream)
        {
            if (context.ActionDescriptor.EndpointMetadata.OfType<IdempotencyDurableAttribute>().SingleOrDefault() is { } durable)
                await ExecuteDurableAsync(context, next, key, durable);
            else await next(); // Unimplemented stream/upload protocols retain their honest stubs.
            return;
        }

        request.EnableBuffering();
        request.Body.Position = 0;
        var bodyHash = await ComputeRequestDigestAsync(request, httpContext.RequestAborted);
        request.Body.Position = 0;
        var route = string.Concat(request.PathBase, request.Path, request.QueryString);
        // La organización resuelta es parte de la ruta lógica; el Host arbitrario nunca da pertenencia.
        if (publicSiteContext.BusinessTenantId is { } businessTenantId)
            route = string.Concat(route, "|public-site:", businessTenantId.ToString("D"));

        var reservation = await store.ReserveAsync(
            tenantContext.TenantId,
            currentUser.UserId ?? currentUser.IntegrationCredentialId ?? Guid.Empty,
            key,
            bodyHash,
            route,
            httpContext.RequestAborted);

        switch (reservation.State)
        {
            case IdempotencyReservationState.Reused:
                context.Result = Problem(httpContext, ErrorType.Validation,
                    ApiErrorCodes.IdempotencyKeyReused, StatusCodes.Status422UnprocessableEntity);
                return;
            case IdempotencyReservationState.InProgress:
                context.Result = Problem(httpContext, ErrorType.Conflict,
                    ApiErrorCodes.InProgress, StatusCodes.Status409Conflict);
                return;
            case IdempotencyReservationState.Replay:
                if (context.ActionDescriptor.EndpointMetadata.OfType<IdempotencyReplayAttribute>().SingleOrDefault() is { } metadata)
                {
                    var verifier = (IIdempotencyReplayVerifier)httpContext.RequestServices.GetRequiredService(metadata.VerifierType);
                    var checkedReplay = await verifier.ValidateAsync(request, reservation.ResponseStatusCode!.Value, reservation.ResponseBody, httpContext.RequestAborted);
                    if (checkedReplay.IsFailure)
                    {
                        var details = ProblemDetailsMapper.FromError(checkedReplay.Error,
                            httpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>(), httpContext);
                        var rejected = new ObjectResult(details) { StatusCode = details.Status };
                        rejected.ContentTypes.Add("application/problem+json");
                        context.Result = rejected;
                        return;
                    }
                }
                httpContext.Response.Headers["Idempotent-Replayed"] = "true";
                if (reservation.ResponseLocation is { } location)
                    httpContext.Response.Headers.Location = location;
                context.Result = new ContentResult
                {
                    StatusCode = reservation.ResponseStatusCode,
                    Content = reservation.ResponseBody,
                    ContentType = reservation.ResponseStatusCode >= 400
                        ? "application/problem+json"
                        : "application/json",
                };
                return;
            case IdempotencyReservationState.Reserved:
                await ExecuteReservedAsync(context, next, reservation.Id);
                return;
            default:
                throw new InvalidOperationException("Unknown idempotency reservation state.");
        }
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var binding = context.HttpContext.RequestServices.GetService<IdempotentRequestContext>();
        if (binding?.ReservationId is { } id && TryResolveReference(context, binding, out var reference))
        {
            binding.HasReference = true;
            // The private UoW has committed. Complete before writing JSON and independently of the client disconnect.
            await store.CompleteReferenceAsync(id, reference, CancellationToken.None);
        }
        await next();
    }

    private static bool TryResolveReference(
        ResultExecutingContext context,
        IdempotentRequestContext binding,
        out IdempotentReference reference)
    {
        if (context.Result is IIdempotentReferencedResult referenced)
        {
            reference = referenced.Reference;
            return true;
        }

        if (binding.CommittedBinding is var (kind, targetId)
            && TryExtractSuccessStatus(context, out var statusCode, out var location))
        {
            reference = new IdempotentReference(kind, targetId, statusCode, location);
            return true;
        }

        reference = default!;
        return false;
    }

    private static bool TryExtractSuccessStatus(
        ResultExecutingContext context,
        out int statusCode,
        out string? location)
    {
        var candidate = (context.Result as IStatusCodeActionResult)?.StatusCode ?? StatusCodes.Status200OK;
        if (candidate is < 200 or >= 300)
        {
            statusCode = 0;
            location = null;
            return false;
        }

        statusCode = candidate;
        location = context.Result switch
        {
            CreatedResult created => created.Location,
            AcceptedResult accepted => accepted.Location,
            CreatedAtActionResult createdAtAction => (createdAtAction.UrlHelper
                ?? context.HttpContext.RequestServices.GetRequiredService<IUrlHelperFactory>().GetUrlHelper(context))
                .Action(createdAtAction.ActionName, createdAtAction.ControllerName, createdAtAction.RouteValues),
            _ => context.HttpContext.Response.Headers.Location.FirstOrDefault(),
        };
        return true;
    }

    private async Task ExecuteDurableAsync(ResourceExecutingContext context, ResourceExecutionDelegate next,
        Guid key, IdempotencyDurableAttribute metadata)
    {
        var http = context.HttpContext;
        var request = http.Request;
        request.EnableBuffering();
        request.Body.Position = 0;
        var (digest, malformedMultipart) = await ComputeDigestAsync(request, http.RequestAborted);
        var rememberBadForm = metadata.RememberMalformedMultipart && malformedMultipart;
        request.Body.Position = 0;
        var route = string.Concat(request.PathBase, request.Path, request.QueryString);
        if (publicSiteContext.BusinessTenantId is { } businessTenantId)
        {
            route = string.Concat(route, "|public-site:", businessTenantId.ToString("D"));
        }

        var binding = http.RequestServices.GetRequiredService<IdempotentRequestContext>();
        binding.Request = new IdempotentRequest(key, digest, route, string.Concat(request.Scheme, "://", request.Host));
        var verifier = (IIdempotentRequestVerifier)http.RequestServices.GetRequiredService(metadata.VerifierType);
        var recovered = await verifier.ValidateAsync(binding.Request, http.RequestAborted);
        if (recovered.IsFailure)
        {
            context.Result = FromError(http, recovered.Error);
            return;
        }
        if (recovered.Value is { } reference)
        {
            await ReplayDurableAsync(context, reference);
            return;
        }
        var reservation = await store.ReserveAsync(tenantContext.TenantId, currentUser.UserId ?? Guid.Empty,
            key, digest, binding.Request.Route, http.RequestAborted);
        switch (reservation.State)
        {
            case IdempotencyReservationState.Reused:
                context.Result = Problem(http, ErrorType.Validation, ApiErrorCodes.IdempotencyKeyReused, 422);
                return;
            case IdempotencyReservationState.InProgress:
                // A commit may have landed between preflight and reservation (or its publication may have failed).
                recovered = await verifier.ValidateAsync(binding.Request, http.RequestAborted);
                if (recovered.IsFailure) context.Result = FromError(http, recovered.Error);
                else if (recovered.Value is { } committed) await ReplayDurableAsync(context, committed);
                else if (await TakeOverStaleAsync(http, reservation.Id) is { } taken) await RunReservedAsync(taken);
                else context.Result = Problem(http, ErrorType.Conflict, ApiErrorCodes.InProgress, 409);
                return;
            case IdempotencyReservationState.Replay:
                if (reservation.Reference is not { } completed)
                    context.Result = rememberBadForm && reservation.ResponseStatusCode == StatusCodes.Status400BadRequest
                        ? Problem(http, ErrorType.Validation, ApiErrorCodes.InvalidRequest, StatusCodes.Status400BadRequest)
                        : Problem(http, ErrorType.Validation, ApiErrorCodes.IdempotencyKeyReused, StatusCodes.Status422UnprocessableEntity);
                else await ReplayDurableAsync(context, completed);
                return;
            case IdempotencyReservationState.Reserved:
                if (rememberBadForm)
                {
                    await store.CompleteAsync(reservation.Id, StatusCodes.Status400BadRequest, string.Empty, null, CancellationToken.None);
                    context.Result = Problem(http, ErrorType.Validation, ApiErrorCodes.InvalidRequest, StatusCodes.Status400BadRequest);
                    return;
                }
                await RunReservedAsync(reservation.Id);
                return;
            default: throw new InvalidOperationException("Unknown durable reservation state.");
        }

        async Task RunReservedAsync(Guid reservationId)
        {
            binding.ReservationId = reservationId;
            try { await next(); }
            finally
            {
                if (!binding.HasReference) await store.ReleaseAsync(reservationId, CancellationToken.None);
            }
        }
    }

    private static async Task ReplayDurableAsync(ResourceExecutingContext context, IdempotentReference reference)
    {
        var http = context.HttpContext;
        var resolver = http.RequestServices
            .GetServices<IIdempotentReplayResolver>()
            .SingleOrDefault(value => value.Kind == reference.Kind);
        var result = resolver is not null
            ? await resolver.ResolveAsync(reference, http.RequestAborted)
            : await http.RequestServices
                .GetRequiredService<IDurableIdempotencyService>()
                .ReplayAsync(reference.Kind, reference.Id, http.RequestAborted);
        if (result.IsFailure) { context.Result = FromError(http, result.Error); return; }
        http.Response.Headers["Idempotent-Replayed"] = "true";
        if (result.Value.ResponseValue is null)
        {
            if (result.Value.Reference.Location is { } location)
            {
                http.Response.Headers.Location = location;
            }

            context.Result = new StatusCodeResult(result.Value.Reference.StatusCode);
            return;
        }

        context.Result = new IdempotentReferenceResult(result.Value.ResponseValue, result.Value.Reference);
    }

    private static ObjectResult FromError(HttpContext http, Error error)
    {
        if (error.Code == ApiErrorCodes.IdempotencyKeyReused)
            return Problem(http, ErrorType.Validation, ApiErrorCodes.IdempotencyKeyReused, 422);
        var details = ProblemDetailsMapper.FromError(error, http.RequestServices.GetRequiredService<ProblemDetailsFactory>(), http);
        var result = new ObjectResult(details) { StatusCode = details.Status };
        result.ContentTypes.Add("application/problem+json");
        return result;
    }

    private async Task ExecuteReservedAsync(
        ResourceExecutingContext context,
        ResourceExecutionDelegate next,
        Guid reservationId)
    {
        var response = context.HttpContext.Response;
        var originalBody = response.Body;
        await using var capture = new MemoryStream();
        response.Body = capture;
        var copyResponse = false;
        var preserveReservation = false;
        try
        {
            var executed = await next();
            if (executed.Exception is not null && !executed.ExceptionHandled)
            {
                await store.ReleaseAsync(reservationId, CancellationToken.None);
                return;
            }

            if (response.StatusCode is >= 200 and <= 499)
            {
                preserveReservation = true;
                var body = Encoding.UTF8.GetString(capture.ToArray());
                await store.CompleteAsync(reservationId, response.StatusCode, body, response.Headers.Location.FirstOrDefault(),
                    CancellationToken.None);
            }
            else
            {
                await store.ReleaseAsync(reservationId, CancellationToken.None);
            }

            copyResponse = true;
        }
        catch
        {
            // Si falló la escritura de la respuesta luego del commit, la reserva queda en curso.
            if (!preserveReservation)
            {
                await store.ReleaseAsync(reservationId, CancellationToken.None);
            }

            throw;
        }
        finally
        {
            response.Body = originalBody;
            if (copyResponse)
            {
                capture.Position = 0;
                await capture.CopyToAsync(originalBody, context.HttpContext.RequestAborted);
            }
        }
    }

    /// <summary>
    /// La huella del pedido: en un multipart, el formulario normalizado (sin el orden entre preguntas ni el boundary); en
    /// otro cuerpo, sus bytes. Un multipart mal formado vuelve a los bytes, y el enlace del formulario responde 400. Un
    /// cuerpo de más (413) o un corte del cliente no se atrapan: el cuerpo no se vuelve a leer.
    /// </summary>
    internal static async Task<string> ComputeRequestDigestAsync(HttpRequest request, CancellationToken ct) =>
        (await ComputeDigestAsync(request, ct)).Hash;

    private static async Task<(string Hash, bool MalformedMultipart)> ComputeDigestAsync(HttpRequest request, CancellationToken ct)
    {
        if (!request.HasFormContentType) return (await RawBodyDigestAsync(request.Body, ct), false);
        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(ct);
        }
        catch (Exception exception) when (exception is InvalidDataException
            || (exception is IOException and not BadHttpRequestException && !ct.IsCancellationRequested))
        {
            return (await RawBodyDigestAsync(request.Body, ct), true);
        }
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        static void Append(IncrementalHash hash, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            Span<byte> length = stackalloc byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
            hash.AppendData(length); hash.AppendData(bytes);
        }
        Append(hash, "form-v1");
        foreach (var field in form.OrderBy(row => row.Key, StringComparer.Ordinal))
        {
            Append(hash, "field"); Append(hash, field.Key);
            Append(hash, ArquitecturaBaseMultitenant.Application.Common.Formatting.VersionWireFormatter.Format(field.Value.Count));
            foreach (var value in field.Value) Append(hash, value ?? string.Empty);
        }
        var arrival = form.Files.ToList();
        var sorted = arrival.OrderBy(row => row.Name, StringComparer.Ordinal).ThenBy(row => row.FileName, StringComparer.Ordinal).ToList();
        foreach (var file in sorted)
        {
            Append(hash, "file"); Append(hash, file.Name); Append(hash, file.FileName); Append(hash, file.ContentType);
            Append(hash, ArquitecturaBaseMultitenant.Application.Common.Formatting.VersionWireFormatter.Format(file.Length));
            await using var content = file.OpenReadStream();
            hash.AppendData(await SHA256.HashDataAsync(content, ct));
        }
        // Las partes de distintas preguntas llegan en cualquier orden; las de una misma pregunta no: su orden es la posición
        // de cada archivo. Solo si difiere del alfabético se suma a la huella, así la de siempre no cambia entre versiones.
        var byQuestion = arrival.OrderBy(row => row.Name, StringComparer.Ordinal).ToList();
        if (!byQuestion.SequenceEqual(sorted))
        {
            Append(hash, "file-order");
            foreach (var file in byQuestion)
                Append(hash, ArquitecturaBaseMultitenant.Application.Common.Formatting.VersionWireFormatter.Format(sorted.IndexOf(file)));
        }
        return (Convert.ToHexString(hash.GetHashAndReset()), false);
    }

    /// <summary>
    /// Sin vínculo confirmado, una reserva en curso más vieja que <c>Idempotency:StaleReservationMinutes</c> quedó de una copia
    /// que murió antes del commit (no corrió su <c>finally</c>): el reintento la retoma en vez de responder 409 hasta que venza.
    /// El vínculo durable, confirmado con el efecto, sigue impidiendo repetir uno ya hecho.
    /// </summary>
    private async Task<Guid?> TakeOverStaleAsync(HttpContext http, Guid reservationId)
    {
        var minutes = http.RequestServices.GetRequiredService<IOptions<IdempotencyOptions>>().Value.StaleReservationMinutes;
        var nowUtc = http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        return await store.TakeOverStaleAsync(reservationId, nowUtc.AddMinutes(-minutes), http.RequestAborted);
    }

    private static async Task<string> RawBodyDigestAsync(Stream body, CancellationToken ct)
    {
        body.Position = 0;
        return Convert.ToHexString(await SHA256.HashDataAsync(body, ct));
    }

    private static ObjectResult Problem(HttpContext context, ErrorType type, string code, int statusCode)
    {
        var details = ProblemDetailsMapper.Create(type, code, ErrorTexts.Get(code), statusCode);
        ProblemDetailsMapper.AddTraceId(details, context);
        var result = new ObjectResult(details) { StatusCode = statusCode };
        result.ContentTypes.Add("application/problem+json");
        return result;
    }
}

/// <summary>Lee la clave <c>Idempotency-Key</c> ya validada por <see cref="IdempotencyFilter"/>.</summary>
public static class IdempotencyControllerExtensions
{
    public static Guid GetIdempotencyKey(this ControllerBase controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (controller.HttpContext.Items.TryGetValue(IdempotencyFilter.KeyItemName, out var value)
            && value is Guid key
            && key != Guid.Empty)
        {
            return key;
        }

        throw new InvalidOperationException(
            "Idempotency-Key was not validated for this request. Mark the action with [Idempotent].");
    }
}
