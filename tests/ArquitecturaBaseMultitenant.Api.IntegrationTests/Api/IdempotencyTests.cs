using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Idempotency;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Api;

/// <summary>
/// Comprueba que pedidos repetidos con la misma clave ejecuten una sola operación y reproduzcan su
/// respuesta. También cubre concurrencia, desconexión y reutilización inválida de claves; la limpieza de las vencidas
/// está en <see cref="IdempotencyCleanupTests"/>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class IdempotencyTests(ApiFactory factory)
{
    [Fact]
    public async Task Created_response_replays_the_original_location_without_executing_again()
    {
        using var client = factory.CreateClient();
        var probe = IdempotencyProbe.Create();
        var key = Guid.NewGuid();
        var body = new IdempotencyTestRequest(probe.Id, "uno");

        using var first = await SendAsync(client, "create", body, key);
        using var anotherClient = factory.CreateClient();
        using var replay = await SendAsync(anotherClient, "create", body, key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(new Uri($"/test/idempotency/resources/{probe.Id:D}", UriKind.Relative), first.Headers.Location);
        Assert.Equal(first.StatusCode, replay.StatusCode);
        Assert.Equal(first.Headers.Location, replay.Headers.Location);
        Assert.Equal(await first.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            await replay.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("true", replay.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal(1, probe.ExecutionCount);
    }

    [Fact]
    public async Task Parallel_requests_with_the_same_key_execute_once_and_replay_the_response()
    {
        using var client = factory.CreateClient();
        var probe = IdempotencyProbe.Create(block: true);
        var key = Guid.NewGuid();
        var body = new IdempotencyTestRequest(probe.Id, "uno");

        var firstTask = SendAsync(client, "create", body, key);
        await probe.Started.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);

        try
        {
            using var concurrent = await SendAsync(client, "create", body, key)
                .WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Conflict, concurrent.StatusCode);
            Assert.Equal("Request.InProgress", await ErrorCodeAsync(concurrent));
        }
        finally
        {
            probe.Release.TrySetResult();
        }

        using var first = await firstTask;
        var firstBody = await first.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var replay = await SendAsync(client, "create", body, key);
        Assert.Equal(first.StatusCode, replay.StatusCode);
        Assert.Equal(firstBody, await replay.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("true", replay.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal(1, probe.ExecutionCount);
    }

    [Fact]
    public async Task Disconnect_after_action_does_not_leave_the_reservation_in_progress()
    {
        using var client = factory.CreateClient();
        var probe = IdempotencyProbe.Create();
        var key = Guid.NewGuid();
        var body = new IdempotencyTestRequest(probe.Id, "uno");

        try
        {
            using var disconnected = await SendAsync(client, "create-abort-after-result", body, key);
        }
        catch (HttpRequestException)
        {
            // La escritura al cliente puede fallar con el RequestAborted simulado.
        }
        catch (TaskCanceledException)
        {
            // TestServer puede propagar el RequestAborted simulado como cancelación.
        }

        using var replay = await SendAsync(client, "create-abort-after-result", body, key);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal("true", replay.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal(1, probe.ExecutionCount);
    }

    [Fact]
    public async Task Same_key_with_another_body_or_route_returns_422()
    {
        using var client = factory.CreateClient();
        var probe = IdempotencyProbe.Create();
        var key = Guid.NewGuid();
        var body = new IdempotencyTestRequest(probe.Id, "uno");

        using var first = await SendAsync(client, "create", body, key);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var otherBody = await SendAsync(client, "create", body with { Name = "dos" }, key);
        Assert.Equal((HttpStatusCode)422, otherBody.StatusCode);
        Assert.Equal("Request.IdempotencyKeyReused", await ErrorCodeAsync(otherBody));

        using var otherRoute = await SendAsync(client, "alternate", body, key);
        Assert.Equal((HttpStatusCode)422, otherRoute.StatusCode);
        Assert.Equal("Request.IdempotencyKeyReused", await ErrorCodeAsync(otherRoute));
        Assert.Equal(1, probe.ExecutionCount);
    }

    [Fact]
    public async Task Missing_or_invalid_key_returns_400_without_executing()
    {
        using var client = factory.CreateClient();
        var probe = IdempotencyProbe.Create();
        var body = new IdempotencyTestRequest(probe.Id, "uno");

        using var missing = await SendAsync(client, "create", body);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("Request.IdempotencyKeyRequired", await ErrorCodeAsync(missing));

        using var invalid = await SendAsync(client, "create", body, Guid.Empty);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("Request.IdempotencyKeyRequired", await ErrorCodeAsync(invalid));
        Assert.Equal(0, probe.ExecutionCount);
    }

    [Fact]
    public async Task Fourxx_response_is_replayed_without_executing_again()
    {
        using var client = factory.CreateClient();
        var probe = IdempotencyProbe.Create();
        var key = Guid.NewGuid();
        var body = new IdempotencyTestRequest(probe.Id, "inválido", BadRequest: true);

        using var first = await SendAsync(client, "create", body, key);
        using var replay = await SendAsync(client, "create", body, key);

        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.Equal(first.StatusCode, replay.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            await replay.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("true", replay.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal(1, probe.ExecutionCount);
    }

    [Fact]
    public async Task Five_xx_response_releases_the_reservation()
    {
        using var client = factory.CreateClient();
        var probe = IdempotencyProbe.Create(failFirst: true);
        var key = Guid.NewGuid();
        var body = new IdempotencyTestRequest(probe.Id, "uno");

        using var first = await SendAsync(client, "create", body, key);
        using var retried = await SendAsync(client, "create", body, key);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.False(retried.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(2, probe.ExecutionCount);
    }

    [Fact]
    public async Task Unhandled_action_exception_releases_the_reservation()
    {
        using var client = factory.CreateClient();
        var probe = IdempotencyProbe.Create(throwFirst: true);
        var key = Guid.NewGuid();
        var body = new IdempotencyTestRequest(probe.Id, "uno");

        using var first = await SendAsync(client, "create", body, key);
        using var retried = await SendAsync(client, "create", body, key);

        Assert.Equal(HttpStatusCode.InternalServerError, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        Assert.False(retried.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(2, probe.ExecutionCount);
    }

    [Fact]
    public async Task Same_key_is_independent_per_user_and_tenant()
    {
        var store = new IdempotencyStore(factory.ConnectionString,
            new FakeTimeProvider(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var key = Guid.NewGuid();
        var userA = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;

        var anonymousA = await store.ReserveAsync(null, userA, key, "hash", "/route", ct);
        var anonymousB = await store.ReserveAsync(null, Guid.NewGuid(), key, "hash", "/route", ct);
        var tenantA = await store.ReserveAsync(Guid.NewGuid(), userA, key, "hash", "/route", ct);

        Assert.All(new[] { anonymousA, anonymousB, tenantA }, reservation =>
            Assert.Equal(IdempotencyReservationState.Reserved, reservation.State));
        Assert.Equal(3, new[] { anonymousA.Id, anonymousB.Id, tenantA.Id }.Distinct().Count());
    }

    [Fact]
    public async Task A_stale_reservation_left_by_a_dead_copy_is_taken_over_once_and_fences_the_old_one()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var store = new IdempotencyStore(factory.ConnectionString, clock);
        var ct = TestContext.Current.CancellationToken;
        var (tenantId, userId, key) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var reservation = await store.ReserveAsync(tenantId, userId, key, "hash", "/route", ct);
        var cutoff = clock.GetUtcNow().UtcDateTime.AddMinutes(-15);

        Assert.Null(await store.TakeOverStaleAsync(reservation.Id, cutoff, ct));
        clock.Advance(TimeSpan.FromMinutes(16));
        cutoff = clock.GetUtcNow().UtcDateTime.AddMinutes(-15);
        var taken = await store.TakeOverStaleAsync(reservation.Id, cutoff, ct);
        Assert.NotNull(taken);
        Assert.NotEqual(reservation.Id, taken);
        Assert.Null(await store.TakeOverStaleAsync(reservation.Id, cutoff, ct));
        Assert.Null(await store.TakeOverStaleAsync(taken.Value, cutoff, ct));

        // La copia vieja pudo guardar igual: completar lo que ya es de otra no es una falla, y tampoco la toca.
        await store.CompleteReferenceAsync(reservation.Id, new IdempotentReference("probe", Guid.NewGuid(), 201, null), ct);
        Assert.Null((await store.FindAsync(tenantId, userId, key, ct))!.ResponseStatusCode);
        await store.CompleteReferenceAsync(taken.Value, new IdempotentReference("probe", Guid.NewGuid(), 201, null), ct);
        Assert.Null(await store.TakeOverStaleAsync(taken.Value, clock.GetUtcNow().UtcDateTime, ct));
    }

    [Fact]
    public async Task Multipart_retry_with_different_boundary_replays_response_and_rejects_different_file_or_field()
    {
        using var client = factory.CreateClient();
        var probe = IdempotencyProbe.Create();
        var key = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;
        byte[] spreadsheet = [0x50, 0x4B, 0x03, 0x04, 0x01];

        using var first = await SendMultipartAsync(client, "boundary-attempt-one", probe.Id, "replace",
            "catalogo.xlsx", spreadsheet, reverseFields: false, key);
        using var replay = await SendMultipartAsync(client, "boundary-attempt-two", probe.Id, "replace",
            "catalogo.xlsx", spreadsheet, reverseFields: true, key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(new Uri($"/test/idempotency/imports/{probe.Id:D}", UriKind.Relative), first.Headers.Location);
        var firstBody = await first.Content.ReadAsStringAsync(ct);
        using (var parsed = JsonDocument.Parse(firstBody))
        {
            Assert.Equal(1, parsed.RootElement.GetProperty("execution").GetInt32());
            Assert.Equal("replace", parsed.RootElement.GetProperty("mode").GetString());
            Assert.Equal("catalogo.xlsx", parsed.RootElement.GetProperty("fileName").GetString());
            Assert.Equal(spreadsheet.Length, parsed.RootElement.GetProperty("length").GetInt64());
        }

        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(first.Headers.Location, replay.Headers.Location);
        Assert.Equal(firstBody, await replay.Content.ReadAsStringAsync(ct));
        Assert.Equal("true", replay.Headers.GetValues("Idempotent-Replayed").Single());
        Assert.Equal(1, probe.ExecutionCount);

        using var differentFile = await SendMultipartAsync(client, "boundary-attempt-three", probe.Id, "replace",
            "catalogo.xlsx", [0x50, 0x4B, 0x03, 0x04, 0x99], reverseFields: false, key);
        Assert.Equal((HttpStatusCode)422, differentFile.StatusCode);
        Assert.Equal("Request.IdempotencyKeyReused", await ErrorCodeAsync(differentFile));

        using var differentField = await SendMultipartAsync(client, "boundary-attempt-four", probe.Id, "append",
            "catalogo.xlsx", spreadsheet, reverseFields: false, key);
        Assert.Equal((HttpStatusCode)422, differentField.StatusCode);
        Assert.Equal("Request.IdempotencyKeyReused", await ErrorCodeAsync(differentField));
        Assert.Equal(1, probe.ExecutionCount);
    }

    [Fact]
    public async Task Malformed_multipart_request_returns_400_instead_of_500()
    {
        using var client = factory.CreateClient();
        var probe = IdempotencyProbe.Create();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/test/idempotency/import")
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes("--unterminated-boundary\r\nContent-Disposition: form-data")),
        };
        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=unterminated-boundary");
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("D"));

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, probe.ExecutionCount);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        string route,
        IdempotencyTestRequest body,
        Guid? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/test/idempotency/{route}")
        {
            Content = JsonContent.Create(body),
        };
        if (key is { } value)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", value.ToString("D"));
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<HttpResponseMessage> SendMultipartAsync(
        HttpClient client,
        string boundary,
        Guid probeId,
        string mode,
        string fileName,
        byte[] fileBytes,
        bool reverseFields,
        Guid key)
    {
        var multipart = new MultipartFormDataContent(boundary);
        var fileContent = new ByteArrayContent(fileBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");

        if (reverseFields)
        {
            multipart.Add(fileContent, "file", fileName);
            multipart.Add(new StringContent(mode, Encoding.UTF8), "mode");
            multipart.Add(new StringContent(probeId.ToString("D"), Encoding.UTF8), "probeId");
        }
        else
        {
            multipart.Add(new StringContent(probeId.ToString("D"), Encoding.UTF8), "probeId");
            multipart.Add(new StringContent(mode, Encoding.UTF8), "mode");
            multipart.Add(fileContent, "file", fileName);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/test/idempotency/import")
        {
            Content = multipart,
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key.ToString("D"));
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<string> ErrorCodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return document.RootElement.GetProperty("code").GetString()!;
    }
}
