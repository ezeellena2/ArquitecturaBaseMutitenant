using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// KAN-440 (ADR 0076 y 0077): los disparos puntuales agendados en RabbitMQ (<see cref="TriggerWhatsAppBroadcast"/> y
/// <see cref="CheckWhatsAppFlowDeprecation"/>) ejecutan las difusiones en su <c>ScheduledAtUtc</c> y deprecan los Flows
/// retirados sin que nada los recorra por reloj, manteniendo idempotentes pausa y reanudación. Las esperas, los cortes y los
/// cruces del retiro, en <see cref="WhatsAppFlowRetirementSignalTests"/> y sus vecinas.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppScheduledTriggersTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Broadcast_scheduled_in_30_seconds_dispatches_via_rabbitmq_between_30_and_35_seconds_and_pause_resume_is_idempotent()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(
                factory,
                new FakeGraph(),
                settings: new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["WhatsApp:ProcessInboundInBackground"] = "true",
                },
                templates: templates)
            .WithFakeCloud();
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        }

        var wabaId = "waba-" + phoneNumberId;
        // Conectar encola la sincronización de plantillas, que puede correr en cualquier momento: el Meta falso tiene que listar la
        // plantilla como el real, o la pasada que llegue después de crearla la borra y el «resume» da 409.
        templates.AfterCreate = account =>
        {
            templates.Accounts[account] = [new WhatsAppMetaTemplate(
                "1", "promo_puntual", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing, RejectionReason: null)];
            return Task.CompletedTask;
        };
        var promo = await CreateTemplateAsync(owner, "Promo puntual", "Marketing", "Hola, tenés {{1}} de descuento.");
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(
            owner,
            wabaId,
            "message_template_status_update",
            new
            {
                @event = "APPROVED",
                message_template_id = 1L,
                message_template_name = "promo_puntual",
                message_template_language = "es_AR",
                reason = "NONE",
            });

        // El peor orden, forzado: una sincronización con la plantilla ya creada y aprobada.
        await WhatsAppTemplateSyncTests.SyncOrganizationAsync(host, tenantId);

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        foreach (var phone in new[] { ana, beto })
        {
            await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, phone, "Hola", Ct);
            _ = await SetConsentAsync(owner, phone, "Accepted");
        }

        // 1. Pausa y reanudación idempotentes: una difusión pausada con el número ya sano se reanuda (incluso con reintento HTTP
        //    idempotente y un disparo duplicado en la cola de RabbitMQ) y cada contacto recibe una sola vez.
        var pausedBroadcast = await ForcePausedBroadcastAsync(host.Services, tenantId, promo, ana, beto);

        var resumeKey = Guid.NewGuid();
        var pausedDetail = await GetDetailAsync(owner, pausedBroadcast);
        var pausedVersion = pausedDetail.GetProperty("broadcast").GetProperty("version").GetUInt32();
        using (var resumed = await PostWithKeyAsync(
                   owner,
                   $"/api/organization/whatsapp/broadcasts/{pausedBroadcast}/resume",
                   new { version = pausedVersion },
                   resumeKey))
        {
            Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        }

        // Reintento HTTP con la misma clave + un mensaje TriggerWhatsAppBroadcast duplicado en RabbitMQ: nunca duplica envíos.
        using (var replayed = await PostWithKeyAsync(
                   owner,
                   $"/api/organization/whatsapp/broadcasts/{pausedBroadcast}/resume",
                   new { version = pausedVersion },
                   resumeKey))
        {
            Assert.Equal(HttpStatusCode.OK, replayed.StatusCode);
        }

        await EnqueueDuplicateTriggerAsync(host.Services, tenantId, pausedBroadcast);
        await WaitUntilAsync(async () =>
        {
            var detail = await GetDetailAsync(owner, pausedBroadcast);
            return detail.GetProperty("broadcast").GetProperty("status").GetString() == "Sending" && detail.GetProperty("broadcast").GetProperty("queued").GetInt32() > 0;
        }, TimeSpan.FromSeconds(10));

        await Task.Delay(TimeSpan.FromMilliseconds(300), Ct);
        Assert.Equal(2, await CountOutboxForBroadcastAsync(host.Services, pausedBroadcast));

        // 2. Difusión programada a +30 s: sin ningún barrido de Hangfire (BackgroundJobs apagado en ApiFactory), sigue
        //    Scheduled antes de cumplirse el plazo y arranca entre los 30 y 35 s por el sobre agendado de RabbitMQ.
        var clock = host.Services.GetRequiredService<TimeProvider>();
        var scheduledAtUtc = clock.GetUtcNow().UtcDateTime.AddSeconds(30);
        var scheduled = await CreateBroadcastAsync(owner, promo, scheduledAtUtc);
        var scheduledId = scheduled.GetProperty("id").GetGuid();

        var waitUntilBeforeDue = scheduledAtUtc.AddSeconds(-3) - clock.GetUtcNow().UtcDateTime;
        if (waitUntilBeforeDue > TimeSpan.Zero)
        {
            await Task.Delay(waitUntilBeforeDue, clock, Ct);
        }
        var beforeDue = await GetDetailAsync(owner, scheduledId);
        Assert.Equal("Scheduled", beforeDue.GetProperty("broadcast").GetProperty("status").GetString());
        Assert.Equal(0, await CountOutboxForBroadcastAsync(host.Services, scheduledId));

        await WaitUntilAsync(async () =>
        {
            var detail = await GetDetailAsync(owner, scheduledId);
            return detail.GetProperty("broadcast").GetProperty("status").GetString() == "Sending" && detail.GetProperty("broadcast").GetProperty("queued").GetInt32() > 0;
        }, TimeSpan.FromSeconds(10));
        // Medí el inicio registrado en la misma transacción que encola, con la precisión de los timestamps de PostgreSQL.
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var dispatch = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppBroadcast>()
            .Where(broadcast => broadcast.Id == scheduledId)
            .Select(broadcast => new { broadcast.ScheduledAtUtc, broadcast.StartedAtUtc })
            .SingleAsync(Ct);
        Assert.NotNull(dispatch.ScheduledAtUtc);
        Assert.NotNull(dispatch.StartedAtUtc);
        var dueUtc = dispatch.ScheduledAtUtc.GetValueOrDefault();
        Assert.InRange(dispatch.StartedAtUtc.GetValueOrDefault(), dueUtc, dueUtc.AddSeconds(5));
        Assert.Equal(2, await CountOutboxForBroadcastAsync(host.Services, scheduledId));
    }

    /// <summary>
    /// Trabajo 12 por el transporte de verdad. Con la organización suspendida el inicio llega y no sale nada. Al reactivarla, la señal de
    /// Plataforma le deja la suya y la difusión sigue sola. Y a una que quedó sin ningún aviso la retoma el arranque.
    /// </summary>
    [Fact]
    public async Task A_reactivated_organization_and_a_broadcast_without_a_signal_continue_via_rabbitmq()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var host = WhatsAppAttentionJourney.Host(isolated, new FakeGraph(), settings: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["WhatsApp:ProcessInboundInBackground"] = "true",
        }).WithFakeCloud();
        using var started = host.CreateClient();
        await using var admin = NpgsqlDataSource.Create(isolated.AdminConnectionString);
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var (tenantId, _) = await WhatsAppBroadcastPacingTests.SeedBroadcastScenarioAsync(isolated, coexistence: false, 0, 0, nowUtc);

        await ChangeOrganizationAsync(organization => organization.Suspend());
        var held = await AddBroadcastAsync(notify: true);
        await WaitUntilAsync(async () => await ServedAsync("whatsapp.trigger-broadcast") == 1, TimeSpan.FromSeconds(20));
        Assert.Equal(0, await CountOutboxForBroadcastAsync(host.Services, held));

        await ChangeOrganizationAsync(organization => organization.Activate());
        await WaitUntilAsync(async () => await CountOutboxForBroadcastAsync(host.Services, held) == 2, TimeSpan.FromSeconds(20));

        var forgotten = await AddBroadcastAsync(notify: false);
        await using (var scope = host.Services.CreateAsyncScope())
            Assert.True((await scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastTriggerService>().RequestRecoveryAsync(Ct)).IsSuccess);
        await WaitUntilAsync(async () => await CountOutboxForBroadcastAsync(host.Services, forgotten) == 2, TimeSpan.FromSeconds(20));
        // Volvió a dejar el inicio y el cierre, y revisó una vez la organización: a nadie le salió dos veces.
        await WaitUntilAsync(async () => await ServedAsync("whatsapp.check-broadcasts") >= 3, TimeSpan.FromSeconds(20));
        Assert.Equal((2, 2), (await CountOutboxForBroadcastAsync(host.Services, held), await CountOutboxForBroadcastAsync(host.Services, forgotten)));

        async Task<Guid> AddBroadcastAsync(bool notify)
        {
            await using var scope = host.Services.CreateAsyncScope();
            return await WhatsAppBroadcastPacingTests.AddBroadcastAsync(scope.ServiceProvider, tenantId, 2, nowUtc, notify: notify);
        }

        async Task ChangeOrganizationAsync(Func<Tenant, Result> change)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var organizations = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
            Assert.True((await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
                change((await organizations.GetByIdAsync(tenantId, ct))!), CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        async Task<long> ServedAsync(string contract)
        {
            await using var command = admin.CreateCommand("""
                SELECT count(*) FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING (origin, effect_key, revision)
                WHERE e.contract = $1 AND e.tenant_id = $2 AND f.status = 'done'
                """);
            command.Parameters.AddWithValue(contract);
            command.Parameters.AddWithValue(tenantId);
            return Assert.IsType<long>(await command.ExecuteScalarAsync(Ct));
        }
    }

    [Fact]
    public async Task Schedule_retirement_check_on_neutral_port_deprecates_retired_flows_via_rabbitmq_even_if_in_use_recheck_was_deferred()
    {
        // La misma copia prepara los datos y consume la cola con los dobles instalados.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var forms = new WhatsAppFlowDeprecationTests.FakeFormSource();
        var meta = new WhatsAppFlowDeprecationTests.FakeFlowClient();
        await using var host = isolated.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("WhatsApp:ProcessInboundInBackground", "true");
            builder.ConfigureTestServices(services => WhatsAppFlowDeprecationTests.UseFakes(services, forms, meta));
        }).WithFakeCloud();

        using var ownerClient = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(host, host, ownerClient, Ct);
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var channel = await ConnectDirectChannelAsync(host.Services, tenantId, nowUtc);
        var retiredVersionId = Guid.CreateVersion7();
        var binding = WhatsAppFlowDeprecationTests.PublishedBinding(channel.WabaId, "991201", nowUtc, versionId: retiredVersionId);
        // Simulamos que una mirada previa mientras la versión estaba activa difirió DeprecationNextCheckAtUtc 15 min hacia el futuro.
        _ = binding.DeferDeprecationCheck(nowUtc.AddMinutes(15), nowUtc);
        await SeedBindingAsync(host.Services, tenantId, binding);
        var formId = Guid.CreateVersion7();
        forms.Versions[formId] = [retiredVersionId];
        forms.Retired.Add(retiredVersionId);

        // Si la transacción de negocio revierte, el sobre de RabbitMQ no sale.
        await using (var rollbackScope = host.Services.CreateAsyncScope())
        {
            var services = rollbackScope.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            var rolledBack = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await services.GetRequiredService<IStructuredFormChannel>().ScheduleRetirementCheckAsync(formId, ct);
                return Result.Failure(Error.Conflict("Test.Rollback", "Simulated rollback."));
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(rolledBack.IsFailure);
        }

        await Task.Delay(TimeSpan.FromMilliseconds(400), Ct);
        Assert.Empty(meta.Deprecations);

        // Al confirmar la transacción, el puerto neutral encola la señal de ese formulario y RabbitMQ depreca en Meta sin barrido.
        await using (var commitScope = host.Services.CreateAsyncScope())
        {
            var services = commitScope.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            var committed = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await services.GetRequiredService<IStructuredFormChannel>().ScheduleRetirementCheckAsync(formId, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(committed.IsSuccess);
        }

        await WaitUntilAsync(async () =>
        {
            var stored = await ReadBindingAsync(host.Services, tenantId, binding.Id);
            return stored.DeprecationState == WhatsAppFlowDeprecationState.Deprecated;
        }, TimeSpan.FromSeconds(10));

        Assert.Single(meta.Deprecations, call => call.MetaFlowId == binding.MetaFlowId);
    }

    private static async Task<Guid> CreateTemplateAsync(HttpClient owner, string name, string category, string body)
    {
        var count = WhatsAppTemplateBase.Placeholders(body);
        using var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", new
        {
            name,
            category,
            language = "es-AR",
            body,
            variables = Enumerable.Range(1, count).Select(index => new { label = "dato " + index, example = "ejemplo" }).ToArray(),
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await WhatsAppAttentionJourney.JsonAsync(created, Ct)).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> SetConsentAsync(HttpClient owner, string phone, string consent)
    {
        using var response = await owner.GetAsync($"/api/organization/whatsapp/contacts?search={Uri.EscapeDataString(phone)}", Ct);
        var json = await WhatsAppAttentionJourney.JsonAsync(response, Ct);
        var contact = Assert.Single(json.GetProperty("contacts").GetProperty("items").EnumerateArray());
        var id = contact.GetProperty("id").GetGuid();
        using var updated = await owner.PutAsJsonAsync(
            $"/api/organization/whatsapp/contacts/{id}",
            new { name = "Cliente", tags = Array.Empty<string>(), consent, version = contact.GetProperty("version").GetUInt32() },
            Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        return id;
    }

    private static async Task<JsonElement> CreateBroadcastAsync(HttpClient owner, Guid templateId, DateTime? scheduledAtUtc)
    {
        using var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/broadcasts", new
        {
            name = "Promo " + Guid.NewGuid().ToString("N")[..6],
            templateId,
            variables = new[] { "20%" },
            audience = new { kind = "AllAccepting" },
            scheduledAtUtc,
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return await WhatsAppAttentionJourney.JsonAsync(created, Ct);
    }

    private static async Task<JsonElement> GetDetailAsync(HttpClient owner, Guid id)
    {
        using var response = await owner.GetAsync($"/api/organization/whatsapp/broadcasts/{id}", Ct);
        return await WhatsAppAttentionJourney.JsonAsync(response, Ct);
    }

    private static Task<HttpResponseMessage> PostWithKeyAsync(HttpClient client, string path, object body, Guid key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("Idempotency-Key", key.ToString("D"));
        return client.SendAsync(request, Ct);
    }

    private static async Task<Guid> ForcePausedBroadcastAsync(
        IServiceProvider root,
        Guid tenantId,
        Guid templateId,
        params string[] phones)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var channel = await db.Set<WhatsAppChannel>().AsNoTracking().SingleAsync(row => row.OrganizationId == tenantId, Ct);
        var customers = await db.Set<WhatsAppCustomer>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && phones.Contains(row.WaId))
            .ToListAsync(Ct);

        var broadcast = WhatsAppBroadcast.Create(
            "Pausada " + Guid.NewGuid().ToString("N")[..6],
            templateId,
            "Promo puntual",
            ["20%"],
            WhatsAppAudienceKind.AllAccepting,
            tag: null,
            scheduledAtUtc: null,
            recipients: customers.Count,
            new Money(0.12m, CurrencyCode.Create("USD").Value));
        broadcast.Pause(channel.Id, WhatsAppBroadcastPauseReason.ChannelReconnectRequired, nowUtc);

        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.Set<WhatsAppBroadcast>().Add(broadcast);
            db.Set<WhatsAppBroadcastRecipient>().AddRange(
                customers.Select(customer => WhatsAppBroadcastRecipient.Create(
                    broadcast.Id,
                    customer.Id,
                    PhoneNumber.Create(customer.WaId).Value,
                    nowUtc)));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        return broadcast.Id;
    }

    private static async Task EnqueueDuplicateTriggerAsync(IServiceProvider root, Guid tenantId, Guid broadcastId)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await services.GetRequiredService<IMessageQueue>().SendAsync(new TriggerWhatsAppBroadcast(tenantId, broadcastId), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task<int> CountOutboxForBroadcastAsync(IServiceProvider root, Guid broadcastId)
    {
        await using var scope = root.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(row => row.Channel == "whatsapp" && row.EncryptedPayload != string.Empty)
            .ToListAsync(Ct);
        var count = 0;
        foreach (var row in rows)
        {
            try
            {
                var payload = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(protector.Unprotect(row.EncryptedPayload));
                if (payload?.BroadcastId == broadcastId)
                {
                    count++;
                }
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
            }
        }

        return count;
    }

    private static async Task<WhatsAppChannel> ConnectDirectChannelAsync(IServiceProvider root, Guid tenantId, DateTime nowUtc)
    {
        var phoneId = WhatsAppAttentionJourney.NewNumberId();
        var channel = WhatsAppChannel.Connect(
            tenantId,
            null,
            phoneId,
            "waba-" + phoneId,
            PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value,
            "Org Triggers",
            false,
            true,
            WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires",
            nowUtc.AddDays(-1));
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            channel.ProtectSecrets(services.GetRequiredService<IWhatsAppTokenProtector>().Protect(channel.Id, "token-trigger"), null);
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantId, "Trigger test channel", nowUtc.AddDays(-1)));
            services.GetRequiredService<ApplicationDbContext>().Add(channel);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return channel;
    }

    private static async Task SeedBindingAsync(IServiceProvider root, Guid tenantId, WhatsAppFlowBinding binding)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppFlowBinding>().Add(binding);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task<WhatsAppFlowBinding> ReadBindingAsync(IServiceProvider root, Guid tenantId, Guid bindingId)
    {
        await using var scope = root.CreateAsyncScope();
        using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppFlowBinding>().AsNoTracking()
            .SingleAsync(row => row.Id == bindingId, Ct);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> predicate, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < timeout)
        {
            if (await predicate())
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), Ct);
        }

        Assert.True(await predicate(), $"Condition was not satisfied within {timeout.TotalSeconds:F1}s.");
    }
}
