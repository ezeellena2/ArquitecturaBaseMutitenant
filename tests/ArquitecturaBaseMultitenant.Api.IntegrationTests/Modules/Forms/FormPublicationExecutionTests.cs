using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// B11 y B12 (KAN-427, ADR 0076 §4 y §5): comprueba que la publicación de Formularios corra por el mensaje durable
/// <see cref="ExecuteFormPublication"/> en la cola dedicada <c>formpublications</c> sin worker de sondeo, que dos mensajes de la misma
/// publicación llamen a Meta una sola vez, que el próximo chequeo quede agendado a su hora en el registro de eventos para RabbitMQ,
/// que con el módulo apagado la fila quede lista sin reclamarse ni reencolarse en la red de seguridad, y que al volver a prender
/// el módulo en Plataforma (<c>IModuleActivationObserver</c>) salga de inmediato sin esperar ningún rescate periódico.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormPublicationExecutionTests(ApiFactory factory)
{
    private const string Root = FormsTestData.Forms;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Publication_created_publishes_via_dedicated_queue_without_polling_worker()
    {
        var channel = new FormPublicationsTests.FakeFormChannel();
        await using var host = CreateHost(channel, workerEnabled: true);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Publicación por mensaje");
        using var http = client;

        var publicationId = await CreateAndStartPublicationAsync(http, "Formulario por cola");
        await WaitForWorkStatusAsync(host.Services, publicationId, FormPublicationWorkStatus.Completed);

        Assert.Single(channel.PublishCalls, id => id == publicationId);

        await using var verifyScope = host.Services.CreateAsyncScope();
        using var _ = verifyScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var publication = await verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<FormPublication>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == publicationId, Ct);
        Assert.Equal(FormPublicationState.Published, publication.State);
    }

    [Fact]
    public async Task Two_messages_for_the_same_publication_call_meta_only_once()
    {
        var channel = new FormPublicationsTests.FakeFormChannel();
        await using var producer = CreateHost(channel, workerEnabled: false);
        var (client, _, _) = await FormsTestData.BusinessAsync(factory, producer, "Publicación duplicada");
        using var http = client;

        var publicationId = await CreateAndStartPublicationAsync(http, "Formulario duplicado");
        Assert.Empty(channel.PublishCalls);

        // Encola un segundo sobre para la misma publicación antes de abrir la réplica consumidora.
        await using (var enqueueScope = producer.Services.CreateAsyncScope())
        {
            var queue = enqueueScope.ServiceProvider.GetRequiredService<IMessageQueue>();
            var unitOfWork = enqueueScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var enqueued = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new ExecuteFormPublication(publicationId), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(enqueued.IsSuccess, enqueued.Error.Code);
        }

        await using var consumer = CreateHost(channel, workerEnabled: true);
        using var _ = consumer.CreateClient();

        await WaitForWorkStatusAsync(consumer.Services, publicationId, FormPublicationWorkStatus.Completed);
        await Task.Delay(250, Ct);

        Assert.Single(channel.PublishCalls, id => id == publicationId);
    }

    [Fact]
    public async Task Pending_meta_outcome_schedules_next_check_at_next_check_at_utc()
    {
        // Este caso inspecciona la cola durable completa. La base propia excluye las publicaciones encoladas por otros casos.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var channel = new FormPublicationsTests.FakeFormChannel();
        var nowUtc = isolated.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expectedNextCheckAtUtc = new DateTime(
            nowUtc.AddMinutes(5).Ticks - (nowUtc.AddMinutes(5).Ticks % TimeSpan.TicksPerMillisecond),
            DateTimeKind.Utc);
        channel.NextPublish = _ => new StructuredPublicationResult(
            StructuredPublicationState.Pending,
            RequiresReview: false,
            FlowName: "Flow · v1 · pendiente",
            ErrorCode: null,
            Issues: [],
            NextCheckAtUtc: expectedNextCheckAtUtc);

        await using var host = CreateHost(channel, workerEnabled: true, isolated);
        var (client, _, _) = await FormsTestData.BusinessAsync(isolated, host, "Chequeo agendado");
        using var http = client;

        var publicationId = await CreateAndStartPublicationAsync(http, "Formulario pendiente");
        await WaitForAttemptsAsync(host.Services, publicationId, expectedAttempts: 1);

        Assert.Equal([publicationId], channel.PublishCalls.ToArray());

        await using var verifyScope = host.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var work = await db.Set<FormPublicationWork>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == publicationId, Ct);
        Assert.Equal(FormPublicationWorkStatus.Pending, work.Status);
        Assert.Equal(expectedNextCheckAtUtc, work.NextCheckAtUtc);

        // El reclamo deja una guardia por si muere el consumidor. La respuesta de Meta agenda otro
        // aviso para consultar el resultado. Son dos entregas del mismo contrato con plazos distintos.
        var lease = host.Services.GetRequiredService<IOptions<FormsOptions>>().Value.PublicationLeaseDuration;
        var pending = await DispatchTestEvents.PendingAsync(host.Services, "forms.execute-publication", Ct);
        var scheduled = pending.Where(row => row.DeliveryAt.HasValue).OrderBy(row => row.DeliveryAt).ToArray();
        Assert.All(scheduled, row =>
        {
            Assert.Equal("formpublications", row.Queue);
            Assert.Equal(publicationId, row.Message.GetProperty("PublicationId").GetGuid());
        });
        Assert.Collection(scheduled,
            guard => Assert.InRange(guard.DeliveryAt!.Value - guard.InsertedAtUtc,
                lease - TimeSpan.FromSeconds(1), lease + TimeSpan.FromSeconds(1)),
            check => Assert.InRange(check.DeliveryAt!.Value, expectedNextCheckAtUtc.AddSeconds(-5), expectedNextCheckAtUtc.AddSeconds(5)));

        // Una reentrega antes de la fecha de consulta no vuelve a publicar ni adelanta el pedido a Meta.
        var replay = await verifyScope.ServiceProvider.GetRequiredService<IFormPublicationExecutionService>()
            .ConsumeAsync(new ExecuteFormPublication(publicationId), Ct);
        Assert.True(replay.IsSuccess, replay.Error.Code);
        Assert.Equal([publicationId], channel.PublishCalls.ToArray());
        Assert.Empty(channel.GetCalls);
    }

    [Fact]
    public async Task Disabled_forms_module_leaves_publication_ready_without_claiming_or_calling_meta()
    {
        var channel = new FormPublicationsTests.FakeFormChannel();
        await using var producer = CreateHost(channel, workerEnabled: false);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(factory, producer, "Módulo apagado");
        using var http = client;

        var publicationId = await CreateAndStartPublicationAsync(http, "Formulario en pausa");
        await DisableFormsAsync(producer.Services, tenantId);

        await using var consumer = CreateHost(channel, workerEnabled: true);
        await using (var consumeScope = consumer.Services.CreateAsyncScope())
        {
            var result = await consumeScope.ServiceProvider
                .GetRequiredService<IFormPublicationExecutionService>()
                .ConsumeAsync(new ExecuteFormPublication(publicationId), Ct);
            Assert.True(result.IsSuccess, result.Error.Code);
        }

        Assert.Empty(channel.PublishCalls);
        await using var verifyScope = producer.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var work = await db.Set<FormPublicationWork>().AsNoTracking().SingleAsync(row => row.Id == publicationId, Ct);
        Assert.Equal(FormPublicationWorkStatus.Pending, work.Status);
        Assert.Equal(0, work.Attempts);
        Assert.Null(work.LeaseExpiresAtUtc);
    }

    [Fact]
    public async Task Rescue_job_does_not_enqueue_when_forms_module_is_off_and_publishes_after_turning_it_back_on()
    {
        // El rescate recorre todas las organizaciones y el consumidor publica lo que encuentre: en la base compartida, las
        // publicaciones pendientes que dejaron otros casos ya vencieron y saldrían por este canal. La base propia las excluye.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var channel = new FormPublicationsTests.FakeFormChannel();
        await using var producer = CreateHost(channel, workerEnabled: false, isolated);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(isolated, producer, "Rescate Formularios");
        using var http = client;

        var publicationId = await CreateAndStartPublicationAsync(http, "Formulario rescatado");

        // Simula una publicación abierta hace más de un minuto cuyo sobre inicial ya no está en la cola, con el módulo apagado.
        await SetFormsEnabledAsync(producer.Services, tenantId, enabled: false);
        var lost = Assert.Single(await DispatchTestEvents.PendingAsync(producer.Services, "forms.execute-publication", Ct),
            row => row.Message.GetProperty("PublicationId").GetGuid() == publicationId);
        await DispatchTestEvents.TakeAsync(producer.Services, "forms.execute-publication", lost.EventId, Ct);
        await using (var tamperScope = producer.Services.CreateAsyncScope())
        {
            var db = tamperScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var nowUtc = tamperScope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var unitOfWork = tamperScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var updated = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var work = await db.Set<FormPublicationWork>().SingleAsync(row => row.Id == publicationId, ct);
                db.Entry(work).Property(row => row.NextCheckAtUtc).CurrentValue = nowUtc.AddMinutes(-2);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(updated.IsSuccess, updated.Error.Code);
        }

        // Con forms apagado para la organización, la red de seguridad no encola nada.
        await RunRescueAsync(producer.Services);

        await Task.Delay(250, Ct);
        Assert.Empty(channel.PublishCalls);
        Assert.Empty(await DispatchTestEvents.PendingAsync(producer.Services, "forms.execute-publication", Ct));

        // Sin consumidor, la activación solo deja su señal. La segunda copia la recibe sin correr rescate.
        using var platform = producer.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var op = await AccountJourney.RegisterAsync(isolated, platform, Ct);
        await PlatformOperators.GrantAsync(producer.Services, op.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(platform, "platform", Ct);

        var featuresDoc = await platform.GetFromJsonAsync<JsonElement>($"/api/platform/tenants/{tenantId:D}/features", Ct);
        var disabledVersion = featuresDoc.EnumerateArray()
            .Single(row => row.GetProperty("key").GetString() == "forms")
            .GetProperty("version").GetUInt32();

        using var reenabledRes = await platform.PutAsJsonAsync($"/api/platform/tenants/{tenantId:D}/features/forms",
            new { enabled = true, source = "Manual", version = disabledVersion, reason = "Reactivar Formularios (KAN-427)" }, Ct);
        await SavedVersion.ReadAsync(reenabledRes, Ct);
        var signal = Assert.Single(await DispatchTestEvents.PendingAsync(producer.Services, "forms.resume-activation", Ct));
        Assert.Equal(tenantId, signal.TenantId);
        Assert.Empty(await DispatchTestEvents.PendingAsync(producer.Services, "forms.execute-publication", Ct));
        Assert.Empty(channel.PublishCalls);

        await using var consumer = CreateHost(channel, workerEnabled: true, isolated);
        using var _ = consumer.CreateClient();

        await WaitForWorkStatusAsync(consumer.Services, publicationId, FormPublicationWorkStatus.Completed);
        Assert.Equal([publicationId], channel.PublishCalls.ToArray());
    }

    /// <summary>
    /// Con el oyente de publicaciones apagado, el rescate repone solo el aviso perdido, incluso con otra organización en espera.
    /// </summary>
    [Fact]
    public async Task Rescue_job_does_not_pile_up_envelopes_while_no_copy_consumes_the_queue()
    {
        var channel = new FormPublicationsTests.FakeFormChannel();
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var producer = CreateHost(channel, workerEnabled: false, isolated);
        var (client, tenantId, _) = await FormsTestData.BusinessAsync(isolated, producer, "Rescate sin consumidor");
        using var http = client;
        var (other, otherTenantId, _) = await FormsTestData.BusinessAsync(isolated, producer, "Otra organización");
        using var otherClient = other;
        Assert.NotEqual(tenantId, otherTenantId);
        var otherId = await CreateAndStartPublicationAsync(otherClient, "Publicación con aviso vigente");

        var publicationId = await CreateAndStartPublicationAsync(http, "Formulario sin consumidor");

        // Simula una publicación lista desde hace más de un minuto cuyo sobre inicial se perdió.
        var lost = Assert.Single(await DispatchTestEvents.PendingAsync(producer.Services, "forms.execute-publication", Ct),
            row => row.Message.GetProperty("PublicationId").GetGuid() == publicationId);
        await DispatchTestEvents.TakeAsync(producer.Services, "forms.execute-publication", lost.EventId, Ct);
        await using (var tamperScope = producer.Services.CreateAsyncScope())
        {
            var db = tamperScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var nowUtc = tamperScope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var unitOfWork = tamperScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var updated = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var work = await db.Set<FormPublicationWork>().SingleAsync(row => row.Id == publicationId, ct);
                db.Entry(work).Property(row => row.NextCheckAtUtc).CurrentValue = nowUtc.AddMinutes(-2);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(updated.IsSuccess, updated.Error.Code);
        }

        await RunRescueAsync(producer.Services);
        var afterFirstPass = await CountQueuedAsync(producer.Services);
        Assert.Equal(2, afterFirstPass);
        var pending = await DispatchTestEvents.PendingAsync(producer.Services, "forms.execute-publication", Ct);
        Assert.Equal(new[] { otherId, publicationId }.Order(), pending.Select(row => row.Message.GetProperty("PublicationId").GetGuid()).Order());

        // Las vueltas siguientes encuentran la publicación lista otra vez, pero su sobre sigue esperando: no lo duplican.
        await RunRescueAsync(producer.Services);
        await RunRescueAsync(producer.Services);
        Assert.Equal(afterFirstPass, await CountQueuedAsync(producer.Services));
        Assert.Empty(channel.PublishCalls);

        await using var consumer = CreateHost(channel, workerEnabled: true, isolated);
        using var receiver = consumer.CreateClient();
        await WaitForWorkStatusAsync(consumer.Services, publicationId, FormPublicationWorkStatus.Completed);
        await WaitForWorkStatusAsync(consumer.Services, otherId, FormPublicationWorkStatus.Completed);
        Assert.Equal(new[] { otherId, publicationId }.Order(), channel.PublishCalls.Order());
    }

    private static async Task RunRescueAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await ActivatorUtilities.CreateInstance<FormPublicationSafetyNetParticipant>(scope.ServiceProvider)
            .RunAsync(startedAtUtc: null, Ct);
    }

    private static async Task<int> CountQueuedAsync(IServiceProvider services) =>
        (await DispatchTestEvents.PendingAsync(services, "forms.execute-publication", Ct)).Count;

    private WebApplicationFactory<Program> CreateHost(FormPublicationsTests.FakeFormChannel channel, bool workerEnabled,
        ApiFactory? isolated = null) =>
        (isolated ?? factory).WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Forms:PublicationWorkerEnabled", workerEnabled ? "true" : "false");
            builder.UseSetting("Forms:ActionWorkerEnabled", workerEnabled ? "true" : "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IStructuredFormChannel>();
                services.AddScoped<IStructuredFormChannel>(_ => channel);
            });
        });

    private static async Task<Guid> CreateAndStartPublicationAsync(HttpClient client, string name)
    {
        using var createRequest = new HttpRequestMessage(HttpMethod.Post, Root)
        {
            Content = JsonContent.Create(new
            {
                name,
                audience = "Both",
                submitLabel = "Enviar",
                questions = new object[]
                {
                    new { type = "ShortText", label = "Cliente", required = true, maxLength = 80 },
                },
            }),
        };
        createRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var created = await client.SendAsync(createRequest, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var formId = (await ReadJsonAsync(created)).GetProperty("id").GetGuid();

        using var checkResponse = await client.PostAsync($"{Root}/{formId}/publication-checks", content: null, Ct);
        Assert.Equal(HttpStatusCode.OK, checkResponse.StatusCode);
        var contentHash = (await ReadJsonAsync(checkResponse)).GetProperty("contentHash").GetString()!;

        using var pubRequest = new HttpRequestMessage(HttpMethod.Post, $"{Root}/{formId}/publications")
        {
            Content = JsonContent.Create(new { contentHash }),
        };
        pubRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var accepted = await client.SendAsync(pubRequest, Ct);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        return (await ReadJsonAsync(accepted)).GetProperty("publicationId").GetGuid();
    }

    private static Task DisableFormsAsync(IServiceProvider services, Guid tenantId) =>
        SetFormsEnabledAsync(services, tenantId, enabled: false);

    internal static async Task SetFormsEnabledAsync(IServiceProvider services, Guid tenantId, bool enabled)
    {
        await using var scope = services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var repo = scope.ServiceProvider.GetRequiredService<ITenantFeatureRepository>();
            await repo.LockAsync(tenantId, "forms", ct);
            var current = await db.Set<TenantFeature>()
                .SingleAsync(row => row.TenantId == tenantId && row.FeatureKey == "forms", ct);
            var updated = current.Update(enabled, TenantFeatureSource.Manual, null);
            Assert.True(updated.IsSuccess, updated.Error.Code);
            repo.MarkUpdated(current);
            scope.ServiceProvider.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(
                    AuditActorKind.System,
                    Guid.Empty,
                    tenantId,
                    "Toggle forms in B12 test",
                    scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
    }

    private static async Task WaitForWorkStatusAsync(IServiceProvider services, Guid publicationId, FormPublicationWorkStatus expected)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            await using var scope = services.CreateAsyncScope();
            var current = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Set<FormPublicationWork>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == publicationId, Ct);
            if (current.Status == expected)
            {
                return;
            }

            await Task.Delay(50, Ct);
        }

        await using var finalScope = services.CreateAsyncScope();
        var finalRow = await finalScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<FormPublicationWork>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == publicationId, Ct);
        Assert.Equal(expected, finalRow.Status);
    }

    private static async Task WaitForAttemptsAsync(IServiceProvider services, Guid publicationId, int expectedAttempts)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            await using var scope = services.CreateAsyncScope();
            var current = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .Set<FormPublicationWork>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == publicationId, Ct);
            if (current.Attempts >= expectedAttempts)
            {
                return;
            }

            await Task.Delay(50, Ct);
        }

        await using var finalScope = services.CreateAsyncScope();
        var finalRow = await finalScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<FormPublicationWork>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == publicationId, Ct);
        Assert.Equal(expectedAttempts, finalRow.Attempts);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return doc.RootElement.Clone();
    }
}
