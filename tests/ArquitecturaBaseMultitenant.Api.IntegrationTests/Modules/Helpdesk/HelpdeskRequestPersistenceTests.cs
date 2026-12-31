using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Dos organizaciones, dos copias de API y pedidos persistidos en PostgreSQL descartable, sin proveedores.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskRequestPersistenceTests(ApiFactory factory)
{
    private const string Base = "/api/organization/helpdesk/";
    private const string Requests = Base + "requests";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Private_requests_are_isolated_and_replay_once_across_replicas()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var replica = host.WithWebHostBuilder(_ => { });
        using var first = Client(host);
        using var second = Client(replica);
        var owner = await AccountJourney.RegisterAsync(host, first, Ct);
        var a = await EnableAsync(host, first, owner, "Primera");
        var b = await EnableAsync(replica, second, await AccountJourney.RegisterAsync(replica, second, Ct), "Segunda");
        Assert.NotEqual(a, b);
        using var duplicate = Client(replica);
        duplicate.DefaultRequestHeaders.Authorization = first.DefaultRequestHeaders.Authorization;
        var key = Guid.NewGuid().ToString("N");
        using var original = await SubmitAsync(first, key, "Privado A");
        Assert.Equal(HttpStatusCode.Accepted, original.StatusCode);
        var created = await ReadAsync(original);
        var id = created.GetProperty("id").GetGuid();
        await AssertVisibleRowsAsync(a, id, 2);
        await AssertVisibleRowsAsync(b, id, 0);
        await AssertVisibleRowsAsync(null, id, 0);
        using var repeated = await SubmitAsync(duplicate, key, "Privado A");
        Assert.Equal(HttpStatusCode.Accepted, repeated.StatusCode);
        Assert.Equal(id, (await ReadAsync(repeated)).GetProperty("id").GetGuid());
        using var changed = await SubmitAsync(duplicate, key, "Otro asunto");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, changed.StatusCode);

        using var own = await first.GetAsync($"{Requests}/{id}", Ct);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal("Privado A", (await ReadAsync(own)).GetProperty("request").GetProperty("title").GetString());
        using var foreign = await second.GetAsync($"{Requests}/{id}", Ct);
        using var missing = await second.GetAsync($"{Requests}/{Guid.NewGuid()}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(foreign.StatusCode, missing.StatusCode);
        Assert.Equal((await ReadAsync(missing)).GetProperty("code").GetString(), (await ReadAsync(foreign)).GetProperty("code").GetString());
        Assert.DoesNotContain("Privado A", await foreign.Content.ReadAsStringAsync(Ct));

        foreach (var route in new[] { Requests, Base + "own-requests" })
        {
            using var mine = await duplicate.GetAsync(route, Ct);
            using var other = await second.GetAsync(route, Ct);
            Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
            Assert.Equal(HttpStatusCode.OK, other.StatusCode);
            Assert.Equal(1, (await ReadAsync(mine)).GetProperty("totalCount").GetInt32());
            Assert.Equal(0, (await ReadAsync(other)).GetProperty("totalCount").GetInt32());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Two_copies_cannot_spend_the_last_slot_twice(bool sharedUploadSlot)
    {
        using var host = HelpdeskTestHost.Installed(factory);
        var hold = new CommitHold(db => db.ChangeTracker.Entries<HelpdeskRequest>().Any());
        using var replica = host.WithWebHostBuilder(builder =>
        {
            hold.Install(builder);
            // Con el lugar compartido la segunda copia frena antes del formulario.
            // Dos reservas locales independientes prueban además el bloqueo real de PostgreSQL.
            if (!sharedUploadSlot)
                builder.ConfigureTestServices(services => services.AddSingleton<IExclusiveSlots, LocalExclusiveSlots>());
        });
        using var first = Client(replica);
        using var second = Client(host);
        await EnableAsync(host, first, await AccountJourney.RegisterAsync(host, first, Ct), "Concurrencia");
        second.DefaultRequestHeaders.Authorization = first.DefaultRequestHeaders.Authorization;
        using var response = await first.GetAsync(Base + "limits", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var count = (await ReadAsync(response)).GetProperty("requestsPerHour").GetInt32();
        for (var i = 1; i < count; i++)
        {
            using var previous = await SubmitAsync(first, Guid.NewGuid().ToString("N"), "Preparación");
            Assert.Equal(HttpStatusCode.Accepted, previous.StatusCode);
        }
        var (accepted, denied) = await hold.RaceAsync(replica.Services,
            () => SubmitAsync(first, Guid.NewGuid().ToString("N"), "Último A"),
            () => SubmitAsync(second, Guid.NewGuid().ToString("N"), "Último B"), Ct);
        using var result = await accepted;
        using var overLimit = await denied;
        Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, overLimit.StatusCode);
        Assert.Equal(sharedUploadSlot ? HelpdeskRequestErrors.UploadBusyCode : HelpdeskRequestErrors.HourlyLimitReachedCode,
            (await ReadAsync(overLimit)).GetProperty("code").GetString());
        Assert.Equal(!sharedUploadSlot, hold.SecondWaited);
        if (sharedUploadSlot)
        {
            using var retry = await SubmitAsync(second, Guid.NewGuid().ToString("N"), "Reintento");
            Assert.Equal(HttpStatusCode.TooManyRequests, retry.StatusCode);
            Assert.Equal(HelpdeskRequestErrors.HourlyLimitReachedCode, (await ReadAsync(retry)).GetProperty("code").GetString());
        }
        using var list = await first.GetAsync(Base + "own-requests", Ct);
        Assert.Equal(count, (await ReadAsync(list)).GetProperty("totalCount").GetInt32());
    }

    [Fact]
    [ConstantQueryRoute("GET /api/organization/helpdesk/own-requests")]
    [ConstantQueryRoute("GET /api/organization/helpdesk/requests")]
    public async Task Lists_filter_before_paging_and_do_not_query_per_row()
    {
        using var installed = HelpdeskTestHost.Installed(factory);
        var recorder = new RequestSqlRecorder();
        using var host = recorder.Attach(installed);
        using var client = Client(host);
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await EnableAsync(host, client, owner, "Páginas");
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(owner.UserId, Ct);
        var requests = services.GetRequiredService<IHelpdeskRequestRepository>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(-2);
        var expected = new HashSet<Guid>();
        var oldest = Guid.Empty;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            for (var i = 0; i <= 1000; i++)
            {
                var row = HelpdeskRequest.Create(owner.UserId, member!.PeriodId!.Value, HelpdeskRequestOrigin.Web,
                    HelpdeskRequestType.Problem, i == 1000 ? "Búsqueda antigua" : $"Catálogo {i}", "Descripción de prueba",
                    HelpdeskVisibility.Private, now.AddSeconds(-(i / 150))).Value;
                Assert.True(expected.Add(row.Id));
                if (i == 1000) oldest = row.Id;
                requests.Add(row, HelpdeskParticipant.ForAuthor(row));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        foreach (var route in new[] { Requests, Base + "own-requests" })
        {
            var path = route + "?search=catalogo&type=Problem&status=Open";
            var (_, large) = await ConstantQueryCount.AssertAsync(recorder, "GET " + route,
                size => ConstantQueryCount.GetPageAsync(client, path, size, Ct, "limit"));
            if (route == Base + "own-requests")
            {
                // Incluso el contador de novedades debe llegar al pedido por id, no solo por organización.
                var pending = large.First(command => command.Sql.Contains("HelpdeskFacts", StringComparison.Ordinal)
                    && command.Sql.Contains("HelpdeskRequests", StringComparison.Ordinal));
                Assert.NotNull(pending.Plan);
                Assert.Contains(pending.Plan.Split('\n'), line => line.Contains("Index Cond", StringComparison.Ordinal)
                    && line.Contains("RequestId", StringComparison.Ordinal) && line.Contains("\\\"Id\\\"", StringComparison.Ordinal));
            }
            using var page = await client.GetAsync(path, Ct);
            var exact = await ReadAsync(page);
            Assert.Equal(1000, exact.GetProperty("totalCount").GetInt32());
            Assert.False(exact.GetProperty("totalCapped").GetBoolean());
            using var more = await client.GetAsync(route, Ct);
            var capped = await ReadAsync(more);
            Assert.Equal(1000, capped.GetProperty("totalCount").GetInt32());
            Assert.True(capped.GetProperty("totalCapped").GetBoolean());
            Assert.DoesNotContain(capped.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetGuid() == oldest);
            using var search = await client.GetAsync(route + "?search=busqueda", Ct);
            Assert.Equal(oldest, Assert.Single((await ReadAsync(search)).GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
            using var invalid = await client.GetAsync(route + "?after=badcursor", Ct);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        using var detail = await client.GetAsync($"{Requests}/{oldest}", Ct);
        Assert.Equal("Búsqueda antigua", (await ReadAsync(detail)).GetProperty("request").GetProperty("title").GetString());
        await WalkAsync(client, expected);
    }

    private static async Task WalkAsync(HttpClient client, HashSet<Guid> expected)
    {
        string? cursor = null;
        var visited = new HashSet<Guid>();
        DateTime? previous = null;
        do
        {
            var path = Requests + "?limit=100" + (cursor is null ? "" : "&after=" + cursor);
            using var response = await client.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var data = await ReadAsync(response);
            var items = data.GetProperty("items");
            Assert.InRange(items.GetArrayLength(), 1, 100);
            foreach (var item in items.EnumerateArray())
            {
                var date = item.GetProperty("createdAtUtc").GetDateTime();
                Assert.True(previous is null || date <= previous);
                previous = date;
                Assert.True(visited.Add(item.GetProperty("id").GetGuid()));
            }
            if (cursor is null)
            {
                using var added = await SubmitAsync(client, Guid.NewGuid().ToString("N"), "Nuevo durante el recorrido");
                Assert.Equal(HttpStatusCode.Accepted, added.StatusCode);
            }
            cursor = data.TryGetProperty("nextCursor", out var next) ? next.GetString() : null;
            Assert.Equal(cursor is not null, data.GetProperty("hasMore").GetBoolean());
        } while (cursor is not null);
        Assert.True(visited.SetEquals(expected));
    }

    // Sin pasar por los filtros de EF. El rol de la aplicación solo puede ver el pedido y su participante en A.
    private async Task AssertVisibleRowsAsync(Guid? tenant, Guid id, long expected)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenant, Ct);
        await using var query = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM tenant."HelpdeskRequests" WHERE "Id" = @id)
                 + (SELECT count(*) FROM tenant."HelpdeskParticipants" WHERE "RequestId" = @id)
            """, connection);
        query.Parameters.AddWithValue("id", id);
        Assert.Equal(expected, await query.ExecuteScalarAsync(Ct));
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    [Fact]
    public async Task Private_capture_and_preview_require_the_visible_request_and_are_saved_only_once()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var first = Client(host);
        using var second = Client(host);
        await EnableAsync(host, first, await AccountJourney.RegisterAsync(host, first, Ct), "Capturas");
        await EnableAsync(host, second, await AccountJourney.RegisterAsync(host, second, Ct), "Otra");
        using var limits = await first.GetAsync(Base + "limits", Ct);
        Assert.True((await ReadAsync(limits)).GetProperty("storageAvailable").GetBoolean());
        var photo = ContractExamplePhoto.Create();
        var key = Guid.NewGuid().ToString("N");
        using var submitted = await SubmitAsync(first, key, "Con captura", photo);
        Assert.Equal(HttpStatusCode.Accepted, submitted.StatusCode);
        var id = (await ReadAsync(submitted)).GetProperty("id").GetGuid();
        using var replay = await SubmitAsync(first, key, "Con captura", photo);
        Assert.Equal(id, (await ReadAsync(replay)).GetProperty("id").GetGuid());
        using var detail = await first.GetAsync($"{Requests}/{id}", Ct);
        var capture = Assert.Single((await ReadAsync(detail)).GetProperty("captures").EnumerateArray());
        var fileId = capture.GetProperty("fileId").GetGuid();
        Assert.Equal(0, capture.GetProperty("position").GetInt32());
        var path = $"{Requests}/{id}/captures/{fileId}";
        foreach (var suffix in new[] { "", "?variant=Thumbnail" })
        {
            using var own = await first.GetAsync(path + suffix, Ct);
            Assert.Equal(HttpStatusCode.OK, own.StatusCode);
            Assert.Equal(suffix.Length == 0 ? "image/png" : "image/jpeg", own.Content.Headers.ContentType?.MediaType);
            Assert.True(own.Headers.CacheControl?.NoStore);
            Assert.Equal("inline", own.Content.Headers.ContentDisposition?.DispositionType);
            Assert.NotEmpty(await own.Content.ReadAsByteArrayAsync(Ct));
            using var foreign = await second.GetAsync(path + suffix, Ct);
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        }
        using var other = await SubmitAsync(first, Guid.NewGuid().ToString("N"), "Sin captura");
        var wrong = (await ReadAsync(other)).GetProperty("id").GetGuid();
        using var swapped = await first.GetAsync($"{Requests}/{wrong}/captures/{fileId}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, swapped.StatusCode);
    }

    [Fact]
    public async Task Forged_png_and_identical_images_are_field_errors_without_a_partial_request()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = Client(host);
        await EnableAsync(host, client, await AccountJourney.RegisterAsync(host, client, Ct), "Inválidas");
        var photo = ContractExamplePhoto.Create();
        foreach (var bytes in new[] { "MZ-no-es-una-imagen"u8.ToArray(), photo })
        {
            using var response = await SubmitAsync(client, Guid.NewGuid().ToString("N"), "Carga inválida", photo, bytes);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await ReadAsync(response);
            Assert.Equal(bytes == photo ? "Helpdesk.Request.DuplicateFile" : HelpdeskRequestErrors.FileTypeNotAllowedCode,
                problem.GetProperty("code").GetString());
            Assert.True(problem.GetProperty("errors").TryGetProperty("files[]", out _));
        }
        using var list = await client.GetAsync(Base + "own-requests", Ct);
        Assert.Equal(0, (await ReadAsync(list)).GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Occupied_person_or_organization_slots_reject_before_validation_and_leave_room_for_another_organization()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = Client(host);
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await EnableAsync(host, client, owner, "Barrera");
        await using var scope = host.Services.CreateAsyncScope();
        var slots = scope.ServiceProvider.GetRequiredService<IExclusiveSlots>();
        await using (var held = await slots.TryTakeAsync(HelpdeskUploadSlotAttribute.Scope, owner.UserId, Ct))
        {
            Assert.NotNull(held);
            var image = PngTestFactory.Monochrome(8192, 4096);
            await Task.WhenAll(Enumerable.Range(0, 30).Select(async _ =>
            {
                using var response = await SubmitAsync(client, Guid.NewGuid().ToString("N"), "Repetido", image);
                Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
                Assert.NotNull(response.Headers.RetryAfter);
                Assert.Equal(HelpdeskRequestErrors.UploadBusyCode, (await ReadAsync(response)).GetProperty("code").GetString());
            }));
        }
        var queue = host.Services.GetRequiredService<HelpdeskUploadQueue>();
        using var first = await queue.TryAcquireAsync(tenant, Ct);
        using var second = await queue.TryAcquireAsync(tenant, Ct);
        var third = queue.TryAcquireAsync(tenant, Ct).AsTask();
        var fourth = queue.TryAcquireAsync(tenant, Ct).AsTask();
        var other = queue.TryAcquireAsync(Guid.NewGuid(), Ct).AsTask();
        Assert.False(other.IsCompleted);
        using var full = await SubmitAsync(client, Guid.NewGuid().ToString("N"), "Sin lugar", new byte[] { 1 });
        Assert.Equal(HttpStatusCode.TooManyRequests, full.StatusCode);
        Assert.NotNull(full.Headers.RetryAfter);
        Assert.Equal(HelpdeskRequestErrors.UploadQueueFullCode, (await ReadAsync(full)).GetProperty("code").GetString());
        first!.Dispose();
        (await third)!.Dispose();
        (await fourth)!.Dispose();
        using var accepted = await other;
        Assert.NotNull(accepted);
    }

    internal static async Task<HttpResponseMessage> SubmitAsync(HttpClient client, string key, string title, params byte[][] images)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Requests);
        request.Headers.Add("Idempotency-Key", key);
        var form = new MultipartFormDataContent
        {
            { new StringContent("Problem"), "type" },
            { new StringContent("Private"), "visibility" },
            { new StringContent(title), "title" },
            { new StringContent("Falla de prueba"), "description" },
        };
        request.Content = form;
        for (var i = 0; i < images.Length; i++)
        {
            var part = new ByteArrayContent(images[i]);
            part.Headers.ContentType = new("image/png");
            form.Add(part, "files[]", $"foto-{i}.png");
        }
        return await client.SendAsync(request, Ct);
    }

    internal static async Task<Guid> EnableAsync(WebApplicationFactory<Program> host, HttpClient client, AccountJourney owner, string name)
    {
        var tenantId = await OrganizationJourney.StageAsync(host, owner, name, Ct);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var feature = TenantFeature.Create(tenantId, HelpdeskFeature.Key, true, TenantFeatureSource.Manual, null);
            services.GetRequiredService<ITenantFeatureRepository>().Add(feature.Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, tenantId, "Habilitar soporte de prueba", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return tenantId;
    }
}
