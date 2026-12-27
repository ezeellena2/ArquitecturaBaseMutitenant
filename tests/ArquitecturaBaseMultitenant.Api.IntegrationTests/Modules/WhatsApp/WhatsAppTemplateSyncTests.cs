using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using System.Collections.Concurrent;
using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// KAN-105 y KAN-188: el estado de una plantilla exige aprobación en todas las cuentas WABA vigentes de la Organización,
/// la sincronización guarda por cuenta en transacciones independientes y crea en Meta, una sola vez, las plantillas propias
/// que falten en una cuenta activa.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppTemplateSyncTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Template_requires_approval_in_all_active_wabas_and_sync_creates_missing_organization_templates()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);

        var numberA = WhatsAppAttentionJourney.NewNumberId();
        using (var connectedA = await WhatsAppAttentionJourney.ConnectAsync(owner, numberA, Ct))
            Assert.Equal(HttpStatusCode.Created, connectedA.StatusCode);
        var wabaA = "waba-" + numberA;

        using var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", new
        {
            name = "Promo Invierno",
            category = "Marketing",
            language = "es-AR",
            body = "Hola {{1}}, tenés {{2}} de ahorro.",
            variables = new[] { new { label = "nombre", example = "Ana" }, new { label = "descuento", example = "25%" } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var templateId = (await WhatsAppAttentionJourney.JsonAsync(created, Ct)).GetProperty("id").GetGuid();
        Assert.Single(templates.Created, item => item.WabaId == wabaA && item.Submission.MetaName == "promo_invierno");

        templates.Accounts[wabaA] =
        [
            new("1", "promo_invierno", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing, null),
        ];
        await SyncOnceAsync(host);

        var approvedSingle = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/templates/{templateId}", Ct), Ct);
        Assert.Equal("Approved", approvedSingle.GetProperty("status").GetString());

        // Al conectar un segundo número en otra cuenta WABA, falta esa copia: ya no puede figurar aprobada en general ni para difusiones.
        var numberB = WhatsAppAttentionJourney.NewNumberId();
        using (var connectedB = await WhatsAppAttentionJourney.ConnectAsync(owner, numberB, Ct))
            Assert.Equal(HttpStatusCode.Created, connectedB.StatusCode);
        var wabaB = "waba-" + numberB;

        var beforeSync = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync("/api/organization/whatsapp/templates", Ct), Ct);
        Assert.Equal(0, beforeSync.GetProperty("approved").GetInt32());
        var detailBeforeSync = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/templates/{templateId}", Ct), Ct);
        Assert.Equal("Pending", detailBeforeSync.GetProperty("status").GetString());

        using (var broadcastWhileMissing = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/broadcasts", new
        {
            name = "Difusión incompleta",
            templateId,
            variables = new[] { "Ana", "25%" },
            audience = new { kind = "AllAccepting" },
            scheduledAtUtc = (DateTime?)null,
        }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, broadcastWhileMissing.StatusCode);
            Assert.Equal(WhatsAppErrors.TemplateNotApprovedCode,
                (await WhatsAppAttentionJourney.JsonAsync(broadcastWhileMissing, Ct)).GetProperty("code").GetString());
        }

        // La sincronización detecta que wabaB está activa y no tiene la plantilla, la crea en Meta y guarda su estado inicial Pending.
        templates.Accounts[wabaB] = [];
        await SyncOnceAsync(host);

        var pushed = Assert.Single(templates.Created, item => item.WabaId == wabaB);
        Assert.Equal(("promo_invierno", "es_AR", WhatsAppTemplateCategory.Marketing),
            (pushed.Submission.MetaName, pushed.Submission.MetaLanguage, pushed.Submission.Category));
        Assert.Equal(["Ana", "25%"], pushed.Submission.Examples);
        Assert.Equal("No recibir más", pushed.Submission.UnsubscribeButton);

        // Cuando Meta aprueba también la copia en wabaB, la plantilla vuelve a figurar aprobada.
        templates.Accounts[wabaB] =
        [
            new("1", "promo_invierno", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing, null),
        ];
        await SyncOnceAsync(host);

        var afterBothApproved = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync("/api/organization/whatsapp/templates", Ct), Ct);
        Assert.Equal(1, afterBothApproved.GetProperty("approved").GetInt32());
        var detailAfterBoth = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/templates/{templateId}", Ct), Ct);
        Assert.Equal("Approved", detailAfterBoth.GetProperty("status").GetString());
    }

    [Fact]
    public async Task An_account_that_cannot_be_saved_keeps_the_others_saved()
    {
        var clientCalls = new CountingTemplateClient();
        var failingWaba = new FailingStateGate();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWhatsAppTemplateClient>();
            services.AddSingleton<IWhatsAppTemplateClient>(clientCalls);
            services.RemoveAll<IWhatsAppTemplateStateRepository>();
            services.AddScoped<IWhatsAppTemplateStateRepository>(provider =>
                new GuardedTemplateStateRepository(new WhatsAppTemplateStateRepository(provider.GetRequiredService<ApplicationDbContext>()), failingWaba));
        }));

        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        string[] accounts = [.. Enumerable.Range(0, 3).Select(_ => WhatsAppAttentionJourney.NewNumberId())];
        foreach (var number in accounts)
        {
            using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        }

        var (wabaA, wabaB, wabaC) = ("waba-" + accounts[0], "waba-" + accounts[1], "waba-" + accounts[2]);
        WhatsAppMetaTemplate Welcome(string id, WhatsAppTemplateStatus status, string? reason = null) =>
            new(id, "bienvenida_" + id, "es_AR", status, WhatsAppTemplateCategory.Utility, reason);
        // Con las tres plantillas en revisión, las tres cuentas tienen algo pendiente y entran en la pasada.
        clientCalls.Accounts[wabaA] = [Welcome("901", WhatsAppTemplateStatus.Pending)];
        clientCalls.Accounts[wabaB] = [Welcome("902", WhatsAppTemplateStatus.Pending)];
        clientCalls.Accounts[wabaC] = [Welcome("903", WhatsAppTemplateStatus.Pending)];
        await SyncOrganizationAsync(host, tenantId);

        failingWaba.WabaId = wabaB;
        clientCalls.Accounts[wabaA] = [Welcome("901", WhatsAppTemplateStatus.Paused)];
        clientCalls.Accounts[wabaB] = [Welcome("902", WhatsAppTemplateStatus.Paused)];
        clientCalls.Accounts[wabaC] = [Welcome("903", WhatsAppTemplateStatus.Rejected, "INVALID_FORMAT")];
        await SyncOnceAsync(host);

        await using var check = host.Services.CreateAsyncScope();
        var states = await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppTemplateState>().AsNoTracking()
            .Where(state => state.WabaId == wabaA || state.WabaId == wabaB || state.WabaId == wabaC)
            .ToDictionaryAsync(state => state.WabaId, state => state.Status, Ct);
        Assert.Equal(WhatsAppTemplateStatus.Paused, states[wabaA]);
        Assert.Equal(WhatsAppTemplateStatus.Pending, states[wabaB]);
        Assert.Equal(WhatsAppTemplateStatus.Rejected, states[wabaC]);
    }

    /// <summary>
    /// El bloqueo de cada trabajo evita dos pasadas a la vez. Si igual se cruzan (una copia lo perdió, o la pasada coincide con el
    /// aviso de un cambio), la reserva de cada operación deja un solo pedido de alta en Meta.
    /// </summary>
    [Fact]
    public async Task Two_runs_at_the_same_time_ask_meta_to_create_a_missing_template_only_once()
    {
        var client = new CountingTemplateClient();
        await using var host = HostWith(factory, client);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (tenantId, _, wabaB) = await TemplateMissingInSecondAccountAsync(factory, host, owner);
        var listed = 0;
        var bothListed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.DuringList = async waba =>
        {
            if (waba != wabaB || bothListed.Task.IsCompleted) return;
            if (Interlocked.Increment(ref listed) == 3) bothListed.TrySetResult();
            // Holgado: las dos vueltas pasan antes por las cuentas que dejaron otras pruebas en la misma base.
            await bothListed.Task.WaitAsync(TimeSpan.FromMinutes(1), Ct);
        };

        await Task.WhenAll(SyncOnceAsync(host), SyncOnceAsync(host), ConsumeOrganizationAsync(host, tenantId));

        Assert.Single(client.Created, waba => waba == wabaB);
    }

    /// <summary>
    /// KAN-678 (revisión del #75): la copia se apaga o pierde su turno justo cuando Meta acaba de crear una plantilla que faltaba.
    /// Igual se guarda como propia: cortada ahí, la vuelta siguiente la importaría como ajena y la plantilla nunca se aprobaría.
    /// </summary>
    [Fact]
    public async Task A_run_cut_while_meta_creates_a_template_still_records_it_as_owned()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var (wabaB, _) = await TemplateMissingInSecondAccountAsync(owner, templates);
        using var lease = new CancellationTokenSource();
        templates.AfterCreate = wabaId => wabaId == wabaB ? lease.CancelAsync() : Task.CompletedTask;

        // La vuelta puede terminar cortada después (frena antes de la cuenta siguiente): eso es lo esperado.
        _ = await Record.ExceptionAsync(() => host.Services.GetRequiredService<WhatsAppTemplateSyncJob>().RunOnceAsync(lease.Token));

        Assert.True(lease.IsCancellationRequested);
        await using var check = host.Services.CreateAsyncScope();
        var state = await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppTemplateState>().AsNoTracking()
            .SingleAsync(row => row.WabaId == wabaB, Ct);
        Assert.False(state.IsUnowned);
    }

    [Fact]
    public async Task With_the_module_off_the_sync_does_not_create_the_missing_templates_in_meta()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var (wabaB, _) = await TemplateMissingInSecondAccountAsync(owner, templates);
        Assert.True(await IsVisitedAsync());

        await WhatsAppAttentionJourney.DisableAsync(host, tenantId, Ct);
        await SyncOnceAsync(host);

        // modulos-habilitados.md: con el módulo apagado, sus trabajos de fondo no atienden a la organización, ni entran a ella.
        Assert.DoesNotContain(templates.Created, item => item.WabaId == wabaB);
        Assert.False(await IsVisitedAsync());

        async Task<bool> IsVisitedAsync()
        {
            await using var scope = host.Services.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>().ListPendingTemplateAccountsAsync([tenantId], Ct))
                .Any(account => account.OrganizationId == tenantId);
        }
    }

    [Fact]
    public async Task A_template_that_meta_does_not_create_leaves_a_warning_with_its_id_and_the_code_of_meta()
    {
        var templates = new FakeTemplates();
        var logs = new CapturedLogs();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), logs, templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var (wabaB, templateId) = await TemplateMissingInSecondAccountAsync(owner, templates);

        templates.Failure = WhatsAppErrors.NumberMetaRejected("131009");
        await SyncOnceAsync(host);

        Assert.DoesNotContain(templates.Created, item => item.WabaId == wabaB);
        // La base es de toda la colección: la vuelta también intenta las plantillas de otras pruebas, cada una con su aviso.
        var warning = Assert.Single(logs.Records, record => record.Level == LogLevel.Warning
            && record.Text.Contains(templateId.ToString(), StringComparison.Ordinal));
        Assert.Contains("could not be created in Meta", warning.Text, StringComparison.Ordinal);
        Assert.Contains("131009", warning.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Hola {{1}}", warning.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unreadable_credential_on_creation_requests_reconnection_without_posting()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, WhatsAppAttentionJourney.NewNumberId(), Ct);
        var id = (await WhatsAppAttentionJourney.JsonAsync(connected, Ct)).GetProperty("id").GetGuid();
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        byte[] invalid = [1, 2, 3];
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            Assert.Equal(1, await db.Set<WhatsAppChannel>().Where(channel => channel.Id == id)
                .ExecuteUpdateAsync(update => update.SetProperty(channel => channel.EncryptedToken, invalid), token));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        using var response = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates",
            new { name = "Sin token", category = "Utility", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, Ct);
        Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(templates.Created);
        Assert.Equal(WhatsAppNumberStatus.ReconnectRequired,
            await db.Set<WhatsAppChannel>().Where(channel => channel.Id == id).Select(channel => channel.Status).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_token_that_meta_rejects_with_190_on_sync_asks_to_reconnect_only_that_number()
    {
        var client = new CountingTemplateClient();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppTemplateClient>();
                services.AddSingleton<IWhatsAppTemplateClient>(client);
            }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var rejected = WhatsAppAttentionJourney.NewNumberId();
        var ids = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var number in new[] { rejected, WhatsAppAttentionJourney.NewNumberId() })
        {
            using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
            ids[number] = (await WhatsAppAttentionJourney.JsonAsync(connected, Ct)).GetProperty("id").GetGuid();
        }
        client.RejectedTokens["waba-" + rejected] = true;

        await SyncOrganizationAsync(host, tenantId);

        var numbers = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync("/api/organization/whatsapp/numbers", Ct), Ct);
        var statuses = numbers.GetProperty("numbers").GetProperty("items").EnumerateArray()
            .ToDictionary(row => row.GetProperty("id").GetGuid(), row => row.GetProperty("status").GetString());
        Assert.Equal(("ReconnectRequired", "Connected"),
            (statuses[ids[rejected]], statuses[ids.Single(pair => pair.Key != rejected).Value]));
    }

    [Fact]
    public async Task A_190_for_a_token_replaced_while_meta_answered_leaves_the_reconnected_number_connected()
    {
        var client = new CountingTemplateClient();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppTemplateClient>();
                services.AddSingleton<IWhatsAppTemplateClient>(client);
            }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        Guid id;
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct))
        {
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
            id = (await WhatsAppAttentionJourney.JsonAsync(connected, Ct)).GetProperty("id").GetGuid();
        }
        var waba = "waba-" + number;
        client.RejectedTokens[waba] = true;
        // La vuelta ya leyó el token; mientras Meta lo rechaza, la persona reconecta el número con uno nuevo.
        client.DuringList = async wabaId =>
        {
            if (wabaId != waba) return;
            client.DuringList = null;
            using var reconnected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
            Assert.Equal(HttpStatusCode.Created, reconnected.StatusCode);
        };

        await SyncOrganizationAsync(host, tenantId);

        var row = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/numbers/{id}", Ct), Ct);
        Assert.Equal("Connected", row.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_template_issued_while_meta_lists_the_account_stays_owned_and_one_meta_no_longer_lists_is_removed()
    {
        var client = new CountingTemplateClient();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppTemplateClient>();
                services.AddSingleton<IWhatsAppTemplateClient>(client);
            }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var waba = "waba-" + number;

        // Una plantilla ajena que Meta tenía en la cuenta y ya no lista.
        client.Accounts[waba] = [new("951", "vieja_ajena", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null)];
        await SyncAccountAsync(host, tenantId, waba);
        client.Accounts[waba] = [];

        // Meta arma la lista antes de que exista la plantilla; mientras responde, la persona la crea y su estado se guarda.
        client.DuringList = async wabaId =>
        {
            if (wabaId != waba) return;
            client.DuringList = null;
            using var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", new
            {
                name = "Aviso Carrera",
                category = "Utility",
                language = "es-AR",
                body = "Hola {{1}}, tu pedido está listo.",
                variables = new[] { new { label = "nombre", example = "Ana" } },
            }, Ct);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        };
        await SyncAccountAsync(host, tenantId, waba);

        await using var check = host.Services.CreateAsyncScope();
        var states = await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppTemplateState>()
            .AsNoTracking().Where(state => state.WabaId == waba).ToListAsync(Ct);
        var issued = Assert.Single(states);
        Assert.Equal(("aviso_carrera", false), (issued.MetaName, issued.IsUnowned));
    }

    [Fact]
    public async Task An_unowned_template_in_meta_never_approves_an_organization_template_and_is_never_deleted()
    {
        var templates = new FakeTemplates();
        var logs = new CapturedLogs();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), logs, templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);

        var numberA = WhatsAppAttentionJourney.NewNumberId();
        var numberB = WhatsAppAttentionJourney.NewNumberId();
        using (var cA = await WhatsAppAttentionJourney.ConnectAsync(owner, numberA, Ct)) Assert.Equal(HttpStatusCode.Created, cA.StatusCode);
        using (var cB = await WhatsAppAttentionJourney.ConnectAsync(owner, numberB, Ct)) Assert.Equal(HttpStatusCode.Created, cB.StatusCode);
        var wabaA = "waba-" + numberA;
        var wabaB = "waba-" + numberB;

        // 1) Huérfano en wabaA (por un timeout previo o carga manual en Meta): la sincronización lo ve aprobado, pero la app nunca lo emitió.
        templates.Accounts[wabaA] =
        [
            new("9901", "promo_segura", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null),
        ];
        templates.Accounts[wabaB] = [];
        await SyncOrganizationAsync(host, tenantId);

        // Al crear «Promo Segura» en la Organización, wabaA rechaza por nombre ocupado y wabaB la crea y aprueba.
        templates.CreateFailures[wabaA] = WhatsAppErrors.TemplateNameTaken;
        using var firstCreated = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", new
        {
            name = "Promo Segura",
            category = "Utility",
            language = "es-AR",
            body = "Hola {{1}}, tu turno nuevo está listo.",
            variables = new[] { new { label = "nombre", example = "Ana" } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, firstCreated.StatusCode);
        var firstJson = await WhatsAppAttentionJourney.JsonAsync(firstCreated, Ct);
        var firstId = firstJson.GetProperty("id").GetGuid();

        templates.Accounts[wabaB] =
        [
            new("1", "promo_segura", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null),
        ];
        await SyncOrganizationAsync(host, tenantId);

        // El huérfano aprobado en wabaA no cuenta como propio: la plantilla sigue Pending y no puede enviarse desde el chat de numberA.
        var firstDetail = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/templates/{firstId}", Ct), Ct);
        Assert.Equal("Pending", firstDetail.GetProperty("status").GetString());

        var customerPhone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, numberA, customerPhone, "Hola", Ct);
        var chatId = Assert.Single((await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync(
            $"/api/organization/whatsapp/customers/conversations?search={Uri.EscapeDataString(customerPhone)}", Ct), Ct))
            .GetProperty("conversations").GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        using (var blockedSend = await WhatsAppAttentionJourney.PostAsync(owner,
            $"/api/organization/whatsapp/customers/conversations/{chatId}/templates",
            new { templateId = firstId, variables = new[] { "Ana" } }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, blockedSend.StatusCode);
            Assert.Equal(WhatsAppErrors.TemplateNotApprovedCode,
                (await WhatsAppAttentionJourney.JsonAsync(blockedSend, Ct)).GetProperty("code").GetString());
        }

        // 2) La baja solo alcanza la variante propia de wabaB.
        templates.DeleteFailures[wabaA] = WhatsAppErrors.NumberMetaRejected("timeout");
        using (var deleted = await owner.DeleteAsync(
            $"/api/organization/whatsapp/templates/{firstId}?version={firstDetail.GetProperty("version").GetUInt32()}", Ct))
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        // Si se vuelve a dar de alta el mismo nombre mientras wabaA sigue ocupada en Meta, wabaA sigue sin aprobarla.
        using var secondCreated = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", new
        {
            name = "Promo Segura",
            category = "Utility",
            language = "es-AR",
            body = "Hola {{1}}, horario actualizado.",
            variables = new[] { new { label = "nombre", example = "Ana" } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, secondCreated.StatusCode);
        var secondId = (await WhatsAppAttentionJourney.JsonAsync(secondCreated, Ct)).GetProperty("id").GetGuid();
        templates.Accounts[wabaB] =
        [
            new("2", "promo_segura", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null),
        ];

        Assert.DoesNotContain(templates.Deleted, item => item.WabaId == wabaA);
        Assert.Contains(templates.Deleted, item => item.WabaId == wabaB);
        templates.CreateFailures.Clear();
        await SyncOrganizationAsync(host, tenantId);
        Assert.DoesNotContain(templates.Deleted, item => item.WabaId == wabaA);
        Assert.DoesNotContain(templates.Created, item => item.WabaId == wabaA);
        var detail = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/templates/{secondId}", Ct), Ct);
        Assert.Equal("Pending", detail.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_second_number_keeps_the_same_accounts_approval_and_resumes_the_first_numbers_request_only_for_its_owner()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var waba = "waba-shared-" + WhatsAppAttentionJourney.NewNumberId();
        var first = await ConnectAsync(owner);
        var second = await ConnectAsync(owner);
        using var created = await CreateAsync("Cita");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var template = await WhatsAppAttentionJourney.JsonAsync(created, Ct);
        templates.Accounts[waba] = [new("1", "cita", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null)];
        await SyncAccountAsync(host, tenantId, waba);
        templates.CreateFailures[waba] = WhatsAppErrors.NumberMetaRejected("timeout");
        using var pending = await CreateAsync("Turno");
        Assert.False(pending.IsSuccessStatusCode);
        templates.CreateFailures.Clear();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var state = await db.Set<WhatsAppTemplateState>().AsNoTracking().SingleAsync(row => row.WabaId == waba && row.MetaName == "turno", Ct);
        var message = new SyncWhatsAppTemplates(tenantId, [first.Id]) { OperationId = state.OperationId };
        Assert.NotNull(message.OperationId);
        Assert.Equal(first.Id, state.SourceChannelId);
        await DisconnectAsync(first);
        var detail = await WhatsAppAttentionJourney.JsonAsync(await owner.GetAsync(
            $"/api/organization/whatsapp/templates/{template.GetProperty("id").GetGuid()}", Ct), Ct);
        Assert.Equal("Approved", detail.GetProperty("status").GetString());
        using (scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId))
        {
            var consumer = scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<SyncWhatsAppTemplates>>();
            Assert.True((await consumer.ConsumeAsync(message, Ct)).IsSuccess);
            Assert.True((await consumer.ConsumeAsync(message, Ct)).IsSuccess);
            Assert.Single(templates.Created, row => row.Submission.MetaName == "turno");
        }
        await DisconnectAsync(second);
        using var next = WhatsAppAttentionJourney.Client(host);
        var (_, otherTenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, next, Ct);
        await ConnectAsync(next);
        await using var other = host.Services.CreateAsyncScope();
        using var otherTenant = other.ServiceProvider.GetRequiredService<ITenantScope>().Enter(otherTenantId);
        var reader = other.ServiceProvider.GetRequiredService<IWhatsAppTemplateReader>();
        Assert.False(await reader.IsApprovedInAsync(waba, "cita", "es_AR", Ct));
        Assert.True((await other.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<SyncWhatsAppTemplates>>()
            .ConsumeAsync(message with { TenantId = otherTenantId }, Ct)).IsSuccess);
        Assert.Empty(templates.Deleted);
        Assert.Equal(2, templates.Created.Count);

        async Task<(Guid Id, uint Version)> ConnectAsync(HttpClient client)
        {
            var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
            using var response = await WhatsAppAttentionJourney.PostAsync(client, "/api/organization/whatsapp/numbers",
                new { code = "signup-" + phoneNumberId, phoneNumberId, wabaId = waba, coexistence = false }, Ct);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var json = await WhatsAppAttentionJourney.JsonAsync(response, Ct);
            return (json.GetProperty("id").GetGuid(), json.GetProperty("version").GetUInt32());
        }

        async Task DisconnectAsync((Guid Id, uint Version) number)
        {
            using var response = await owner.DeleteAsync($"/api/organization/whatsapp/numbers/{number.Id}?version={number.Version}", Ct);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Task<HttpResponseMessage> CreateAsync(string name) => WhatsAppAttentionJourney.PostAsync(owner,
            "/api/organization/whatsapp/templates", new { name, category = "Utility", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, Ct);
    }

    /// <summary>
    /// Una plantilla es de la cuenta y no del número que la pidió: la termina el que sirva, queda a su cargo y por eso la app la ve aprobada.
    /// Primero uno conectado, después otro que todavía sirva, y nunca uno que hay que reconectar.
    /// </summary>
    [Theory]
    [InlineData("source_disconnected")]
    [InlineData("source_reconnects")]
    [InlineData("only_a_restricted_one_works")]
    public async Task A_template_is_finished_and_deleted_through_whichever_number_of_its_account_still_works(string situation)
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var waba = "waba-three-" + WhatsAppAttentionJourney.NewNumberId();
        var source = await ConnectNumberAsync(owner, waba);
        var second = await ConnectNumberAsync(owner, waba);
        var third = await ConnectNumberAsync(owner, waba);
        templates.CreateFailures[waba] = WhatsAppErrors.NumberMetaRejected("timeout");
        using (var pending = await CreateTemplateAsync(owner, "Turno")) Assert.False(pending.IsSuccessStatusCode);
        templates.CreateFailures.Clear();
        var worker = situation == "source_reconnects" ? second : third;
        if (situation != "source_reconnects") await SetStatusAsync(host, second.Id, WhatsAppNumberStatus.ReconnectRequired);
        if (situation == "only_a_restricted_one_works") await SetStatusAsync(host, third.Id, WhatsAppNumberStatus.Restricted);
        if (situation == "source_disconnected") await DisconnectNumberAsync(owner, source);
        else await SetStatusAsync(host, source.Id, WhatsAppNumberStatus.ReconnectRequired);

        await SyncOrganizationAsync(host, tenantId);

        Assert.Equal("turno", Assert.Single(templates.Created).Submission.MetaName);
        var state = Assert.Single(await StatesAsync(host, waba));
        Assert.Equal((null, null, "1"), (state.OperationId, state.ReviewReason, state.MetaTemplateId));
        Assert.Equal(worker.Id, state.SourceChannelId);
        templates.Accounts[waba] = [new("1", "turno", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null)];
        await SyncOrganizationAsync(host, tenantId);
        var template = await WhatsAppAttentionJourney.JsonAsync(
            await owner.GetAsync($"/api/organization/whatsapp/templates/{state.SourceTemplateId}", Ct), Ct);
        Assert.Equal("Approved", template.GetProperty("status").GetString());
        using var deleted = await owner.DeleteAsync(
            $"/api/organization/whatsapp/templates/{state.SourceTemplateId}?version={template.GetProperty("version").GetUInt32()}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal("turno", Assert.Single(templates.Deleted).MetaName);
        Assert.Empty(await StatesAsync(host, waba));
    }

    /// <summary>
    /// El número se desconecta, o pasa a pedir reconexión, mientras Meta contesta su pedido. Lo que Meta confirmó queda guardado igual. Lo
    /// que no contestó sigue pendiente por el otro número de la cuenta, con su propio aviso, y nada queda en revisión.
    /// </summary>
    [Theory]
    [InlineData("created")]
    [InlineData("created_by_one_that_reconnects")]
    [InlineData("deleted")]
    [InlineData("unanswered")]
    public async Task A_number_that_leaves_while_meta_answers_never_leaves_its_template_in_review(string answer)
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var waba = "waba-leaves-" + WhatsAppAttentionJourney.NewNumberId();
        var leaving = await ConnectNumberAsync(owner, waba);
        var staying = await ConnectNumberAsync(owner, waba);
        if (answer == "deleted")
        {
            using var created = await CreateTemplateAsync(owner, "Turno");
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            templates.AfterDelete = _ => DisconnectNumberAsync(owner, leaving);
            var template = await WhatsAppAttentionJourney.JsonAsync(created, Ct);
            using var deleted = await owner.DeleteAsync(
                $"/api/organization/whatsapp/templates/{template.GetProperty("id").GetGuid()}?version={template.GetProperty("version").GetUInt32()}", Ct);
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.Empty(await StatesAsync(host, waba));
            return;
        }

        if (answer == "created") templates.AfterCreate = _ => DisconnectNumberAsync(owner, leaving);
        else if (answer != "unanswered") templates.AfterCreate = _ => SetStatusAsync(host, leaving.Id, WhatsAppNumberStatus.ReconnectRequired);
        else templates.BeforeCreate = async _ =>
        {
            await DisconnectNumberAsync(owner, leaving);
            templates.CreateFailures[waba] = WhatsAppErrors.NumberMetaRejected("timeout");
        };
        using (var created = await CreateTemplateAsync(owner, "Turno")) Assert.Equal(answer != "unanswered", created.IsSuccessStatusCode);

        var state = Assert.Single(await StatesAsync(host, waba));
        Assert.Equal((staying.Id, null), (state.SourceChannelId, state.ReviewReason));
        if (answer != "unanswered") Assert.Equal((null, "1", false), (state.OperationId, state.MetaTemplateId, state.IsUnowned));
        else
        {
            var id = Assert.IsType<Guid>(state.OperationId);
            Assert.Contains(await ScheduledAsync(tenantId, id), notice => notice.ChannelIds.Contains(staying.Id));
        }
    }

    /// <summary>
    /// Antes de volver a pedir un alta se compara con lo que hay en Meta. Si en ese rato el número pasa a pedir reconexión, todavía no salió
    /// nada: la retoma enseguida el otro número de la cuenta.
    /// </summary>
    [Fact]
    public async Task A_number_that_stops_working_before_asking_hands_its_template_over()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var waba = "waba-hands-" + WhatsAppAttentionJourney.NewNumberId();
        var leaving = await ConnectNumberAsync(owner, waba);
        var staying = await ConnectNumberAsync(owner, waba);
        templates.CreateFailures[waba] = WhatsAppErrors.NumberMetaRejected("timeout");
        using (var pending = await CreateTemplateAsync(owner, "Turno")) Assert.False(pending.IsSuccessStatusCode);
        templates.CreateFailures.Clear();
        templates.DuringList = _ => SetStatusAsync(host, leaving.Id, WhatsAppNumberStatus.ReconnectRequired);
        var id = Assert.IsType<Guid>(Assert.Single(await StatesAsync(host, waba)).OperationId);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var accounts = await scope.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>().ListTemplateAccountsAsync(false, Ct);
            Assert.True((await scope.ServiceProvider.GetRequiredService<WhatsAppTemplateIssuer>()
                .ExecuteAsync(accounts.Single(account => account.ChannelId == leaving.Id), id, true, Ct)).IsSuccess);
        }

        Assert.Empty(templates.Created);
        var state = Assert.Single(await StatesAsync(host, waba));
        Assert.Equal((staying.Id, id, null, null), (state.SourceChannelId, state.OperationId, state.ReviewReason, state.StartedAtUtc));
        Assert.Contains(await ScheduledAsync(tenantId, id), notice => notice.ChannelIds.Contains(staying.Id));
    }

    /// <summary>
    /// La falla de un número llega tarde, cuando otro de la cuenta ya la retomó: no le suelta la reserva, que es lo que evita pedirla dos
    /// veces a Meta.
    /// </summary>
    [Fact]
    public async Task A_late_failure_does_not_release_the_number_that_took_the_template()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var waba = "waba-late-" + WhatsAppAttentionJourney.NewNumberId();
        var first = await ConnectNumberAsync(owner, waba);
        var second = await ConnectNumberAsync(owner, waba);
        templates.CreateFailures[waba] = WhatsAppErrors.NumberMetaRejected("timeout");
        using (var pending = await CreateTemplateAsync(owner, "Turno")) Assert.False(pending.IsSuccessStatusCode);
        var id = Assert.IsType<Guid>(Assert.Single(await StatesAsync(host, waba)).OperationId);
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var numbers = await scope.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>().ListAccountNumbersAsync(waba, Ct);
        var operations = scope.ServiceProvider.GetRequiredService<IWhatsAppTemplateOperationService>();
        var (late, current) = (numbers.Single(row => row.ChannelId == first.Id), numbers.Single(row => row.ChannelId == second.Id));
        Assert.NotNull((await operations.BeginAsync(late, id, Ct)).Value);
        // Pasó el plazo de su reserva y la tomó el otro.
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, await db.Set<WhatsAppTemplateState>().Where(row => row.WabaId == waba).ExecuteUpdateAsync(set => set
            .SetProperty(row => row.StartedAtUtc, TimeProvider.System.GetUtcNow().UtcDateTime.AddMinutes(-10)), Ct));
        db.ChangeTracker.Clear();
        Assert.NotNull((await operations.BeginAsync(current, id, Ct)).Value);

        Assert.True((await operations.FinishAsync(late, id, null, null, true, Ct)).IsSuccess);

        var state = Assert.Single(await StatesAsync(host, waba));
        Assert.Equal((second.Id, id), (state.SourceChannelId, state.OperationId));
        Assert.NotNull(state.StartedAtUtc);
    }

    /// <summary>
    /// Meta rechaza el token del número que la estaba creando. Ese pide reconectarse, y el aviso vuelve por el otro número de la cuenta en
    /// vez de darse por terminado hasta la pasada diaria.
    /// </summary>
    [Fact]
    public async Task A_rejected_token_leaves_the_notice_to_the_other_number_of_the_account()
    {
        var templates = new FakeTemplates();
        var graph = new FakeGraph { Token = "rejected-token" };
        await using var host = WhatsAppAttentionJourney.Host(factory, graph, templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var waba = "waba-token-" + WhatsAppAttentionJourney.NewNumberId();
        var rejected = await ConnectNumberAsync(owner, waba);
        graph.Token = "good-token";
        var working = await ConnectNumberAsync(owner, waba);
        templates.CreateFailures[waba] = WhatsAppErrors.NumberMetaRejected("timeout");
        using (var pending = await CreateTemplateAsync(owner, "Turno")) Assert.False(pending.IsSuccessStatusCode);
        templates.CreateFailures.Clear();
        templates.RejectedTokens["rejected-token"] = true;
        templates.AfterCreate = _ =>
        {
            templates.Accounts[waba] = [new("1", "turno", "es_AR", WhatsAppTemplateStatus.Pending, WhatsAppTemplateCategory.Utility, null)];
            return Task.CompletedTask;
        };
        var notice = new SyncWhatsAppTemplates(tenantId, [rejected.Id]) { OperationId = Assert.Single(await StatesAsync(host, waba)).OperationId };

        Assert.True((await ConsumeAsync(notice)).IsFailure);
        Assert.Empty(templates.Created);
        Assert.True((await ConsumeAsync(notice)).IsSuccess);

        Assert.Single(templates.Created);
        var state = Assert.Single(await StatesAsync(host, waba));
        Assert.Equal((working.Id, null, null), (state.SourceChannelId, state.OperationId, state.ReviewReason));

        async Task<Result> ConsumeAsync(SyncWhatsAppTemplates message)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            return await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<SyncWhatsAppTemplates>>().ConsumeAsync(message, Ct);
        }
    }

    /// <summary>
    /// Abrir la pantalla deja un aviso cada diez minutos. Con un error que no se va, cada uno insiste unos minutos y termina: si insistiera
    /// un día, una sola cuenta taparía la cola de WhatsApp.
    /// </summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(6, true)]
    public async Task A_general_notice_stops_insisting_after_a_few_minutes(int minutesAgo, bool finishes)
    {
        var client = new CountingTemplateClient();
        await using var host = HostWith(factory, client);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (tenantId, wabaA, _) = await TemplateMissingInSecondAccountAsync(factory, host, owner);
        client.Unavailable[wabaA] = true;
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var channel = (await scope.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>().ListTemplateAccountsAsync(false, Ct))
            .Single(account => account.WabaId == wabaA).ChannelId;

        var consumed = await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<SyncWhatsAppTemplates>>().ConsumeAsync(
            new SyncWhatsAppTemplates(tenantId, [channel]) { RequestedAtUtc = TimeProvider.System.GetUtcNow().UtcDateTime.AddMinutes(-minutesAgo) }, Ct);

        Assert.Equal(finishes, consumed.IsSuccess);
        Assert.Equal(1, client.ListCount(wabaA));
    }

    private static async Task<(Guid Id, uint Version)> ConnectNumberAsync(HttpClient owner, string wabaId)
    {
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using var response = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
            new { code = "signup-" + phoneNumberId, phoneNumberId, wabaId, coexistence = false }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await WhatsAppAttentionJourney.JsonAsync(response, Ct);
        return (json.GetProperty("id").GetGuid(), json.GetProperty("version").GetUInt32());
    }

    private static async Task DisconnectNumberAsync(HttpClient owner, (Guid Id, uint Version) number)
    {
        using var response = await owner.DeleteAsync($"/api/organization/whatsapp/numbers/{number.Id}?version={number.Version}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static Task<HttpResponseMessage> CreateTemplateAsync(HttpClient owner, string name) => WhatsAppAttentionJourney.PostAsync(owner,
        "/api/organization/whatsapp/templates", new { name, category = "Utility", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, Ct);

    private static async Task SetStatusAsync(WebApplicationFactory<Program> host, Guid channelId, WhatsAppNumberStatus status)
    {
        await using var scope = host.Services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>()
            .Where(channel => channel.Id == channelId).ExecuteUpdateAsync(set => set.SetProperty(channel => channel.Status, status), Ct));
    }

    private static async Task<WhatsAppTemplateState[]> StatesAsync(WebApplicationFactory<Program> host, string wabaId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppTemplateState>().AsNoTracking()
            .Where(row => row.WabaId == wabaId).ToArrayAsync(Ct);
    }

    /// <summary>Los avisos guardados de esa operación.</summary>
    private async Task<IReadOnlyList<SyncWhatsAppTemplates>> ScheduledAsync(Guid tenantId, Guid operationId)
    {
        await using var db = NpgsqlDataSource.Create(factory.AdminConnectionString);
        await using var command = db.CreateCommand("SELECT payload FROM dispatch.dispatch_events WHERE contract='whatsapp.sync-templates' AND tenant_id=$1");
        command.Parameters.AddWithValue(tenantId);
        var found = new List<SyncWhatsAppTemplates>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            var message = System.Text.Json.JsonSerializer.Deserialize<SyncWhatsAppTemplates>(reader.GetFieldValue<byte[]>(0))!;
            if (message.OperationId == operationId) found.Add(message);
        }

        return found;
    }

    [Fact]
    public async Task Connecting_an_account_again_takes_back_only_what_its_disconnection_stopped()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var waba = "waba-back-" + WhatsAppAttentionJourney.NewNumberId();
        var number = await ConnectAsync(owner);
        await CreateAsync("Cita", HttpStatusCode.Created);
        var removed = await CreateAsync("Vieja", HttpStatusCode.Created);
        var deletedMeanwhile = await CreateAsync("Descartada", HttpStatusCode.Created);
        // Meta ya tenía «ajena» cuando el alta de la app no obtuvo respuesta: queda en revisión porque no se sabe de quién es.
        templates.Accounts[waba] = [Approved("1", "cita"), Approved("2", "vieja"), Approved("3", "descartada"), Approved("9", "ajena")];
        await InterruptedAsync(templates.CreateFailures, () => CreateAsync("Ajena", HttpStatusCode.ServiceUnavailable));
        await SyncOrganizationAsync(host, tenantId);
        // La desconexión corta un alta y un retiro.
        await InterruptedAsync(templates.CreateFailures, () => CreateAsync("Turno", HttpStatusCode.ServiceUnavailable));
        await InterruptedAsync(templates.DeleteFailures, () => DeleteAsync(removed));
        templates.Created.Clear();
        templates.Deleted.Clear();
        await DisconnectAsync(owner, number);
        Assert.Equal("ajena:ownership_unconfirmed cita:account_disconnected descartada:account_disconnected turno:account_disconnected "
            + "vieja:account_disconnected", await ReviewsAsync());
        await DeleteAsync(deletedMeanwhile);

        // Si la cuenta la conecta otra organización, no le toca nada.
        using var next = WhatsAppAttentionJourney.Client(host);
        var (_, nextTenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, next, Ct);
        var borrowed = await ConnectAsync(next);
        Assert.False(await IsApprovedAsync(nextTenantId));
        Assert.Contains("cita:account_disconnected", await ReviewsAsync(), StringComparison.Ordinal);
        await DisconnectAsync(next, borrowed);

        // La misma organización, con otro número de la cuenta: la aprobada sirve enseguida.
        var back = await ConnectAsync(owner);
        Assert.True(await IsApprovedAsync(tenantId));
        Assert.Equal("ajena:ownership_unconfirmed descartada:account_disconnected", await ReviewsAsync());
        await SyncOrganizationAsync(host, tenantId);
        Assert.Equal(["turno"], templates.Created.Select(item => item.Submission.MetaName));
        Assert.Equal(["vieja"], templates.Deleted.Select(item => item.MetaName));
        var states = await StatesAsync();
        Assert.Equal(["ajena", "cita", "descartada", "turno"], states.Select(state => state.MetaName));
        Assert.All(states.Where(state => state.MetaName is "cita" or "turno"),
            state => Assert.Equal((false, (Guid?)back.Id, (Guid?)null), (state.IsUnowned, state.SourceChannelId, state.OperationId)));
        Assert.Equal("ajena:ownership_unconfirmed descartada:account_disconnected", await ReviewsAsync());

        static WhatsAppMetaTemplate Approved(string id, string name) =>
            new(id, name, "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null);

        async Task InterruptedAsync<T>(ConcurrentDictionary<string, Error> failures, Func<Task<T>> request)
        {
            failures[waba] = WhatsAppErrors.NumberMetaRejected("timeout");
            await request();
            failures.Clear();
        }

        async Task<(Guid Id, uint Version)> ConnectAsync(HttpClient client)
        {
            var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
            using var response = await WhatsAppAttentionJourney.PostAsync(client, "/api/organization/whatsapp/numbers",
                new { code = "signup-" + phoneNumberId, phoneNumberId, wabaId = waba, coexistence = false }, Ct);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return Key(await WhatsAppAttentionJourney.JsonAsync(response, Ct));
        }

        async Task DisconnectAsync(HttpClient client, (Guid Id, uint Version) connected)
        {
            using var response = await client.DeleteAsync($"/api/organization/whatsapp/numbers/{connected.Id}?version={connected.Version}", Ct);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        async Task<(Guid Id, uint Version)> CreateAsync(string name, HttpStatusCode status)
        {
            using var response = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates",
                new { name, category = "Utility", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, Ct);
            Assert.Equal(status, response.StatusCode);
            return response.IsSuccessStatusCode ? Key(await WhatsAppAttentionJourney.JsonAsync(response, Ct)) : default;
        }

        async Task<HttpStatusCode> DeleteAsync((Guid Id, uint Version) template)
        {
            using var response = await owner.DeleteAsync($"/api/organization/whatsapp/templates/{template.Id}?version={template.Version}", Ct);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            return response.StatusCode;
        }

        static (Guid Id, uint Version) Key(System.Text.Json.JsonElement json) =>
            (json.GetProperty("id").GetGuid(), json.GetProperty("version").GetUInt32());

        async Task<bool> IsApprovedAsync(Guid organizationId)
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
            return await scope.ServiceProvider.GetRequiredService<IWhatsAppTemplateReader>().IsApprovedInAsync(waba, "cita", "es_AR", Ct);
        }

        async Task<List<WhatsAppTemplateState>> StatesAsync()
        {
            await using var scope = host.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppTemplateState>().AsNoTracking()
                .Where(state => state.WabaId == waba).OrderBy(state => state.MetaName).ToListAsync(Ct);
        }

        async Task<string> ReviewsAsync() => string.Join(' ', (await StatesAsync()).Where(state => state.ReviewReason is not null)
            .Select(state => state.MetaName + ":" + state.ReviewReason));
    }

    [Fact]
    public async Task A_single_taken_name_persists_the_review_without_creating_an_organization_template()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        var waba = "waba-" + number;
        templates.Accounts[waba] = [new("42", "cita", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null)];
        await SyncAccountAsync(host, tenantId, waba);
        using var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates",
            new { name = "Cita", category = "Utility", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, Ct);
        Assert.False(created.IsSuccessStatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var blocked = await db.Set<WhatsAppTemplateState>().AsNoTracking().SingleAsync(row => row.WabaId == waba, Ct);
        Assert.Equal("name_taken", blocked.ReviewReason);
        Assert.True(blocked.IsUnowned);
        Assert.False(await db.Set<WhatsAppTemplate>().AnyAsync(row => row.MetaName == "cita", Ct));
        Assert.Empty(templates.Created);
        Assert.Empty(templates.Deleted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_active_claim_defers_without_burning_retries_and_only_its_own_notice_can_give_it_up(bool targeted)
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var (missing, _) = await TemplateMissingInSecondAccountAsync(owner, templates);
        templates.CreateFailures[missing] = WhatsAppErrors.NumberMetaRejected("timeout");
        Assert.True((await ConsumeOrganizationAsync(host, tenantId)).IsFailure);
        await using var scope = host.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        using var tenant = sp.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = sp.GetRequiredService<ApplicationDbContext>();
        var account = (await sp.GetRequiredService<IWhatsAppChannelReader>().ListTemplateAccountsAsync(false, Ct)).Single(row => row.WabaId == missing);
        var state = await db.Set<WhatsAppTemplateState>().AsNoTracking().SingleAsync(row => row.WabaId == missing, Ct);
        var id = Assert.IsType<Guid>(state.OperationId);
        var operations = sp.GetRequiredService<IWhatsAppTemplateOperationService>();
        Assert.NotNull((await operations.BeginAsync(account, id, Ct)).Value);
        var consumer = sp.GetRequiredService<IQueuedMessageConsumer<SyncWhatsAppTemplates>>();
        var message = new SyncWhatsAppTemplates(tenantId, [account.ChannelId]) { OperationId = targeted ? id : null };
        Assert.True((await consumer.ConsumeAsync(message, Ct)).IsSuccess);
        Assert.True((await operations.FinishAsync(account, id, null, null, true, Ct)).IsSuccess);
        await consumer.GiveUpAsync(message, Ct);
        templates.CreateFailures.Clear();
        await SyncOrganizationAsync(host, tenantId);
        var after = await db.Set<WhatsAppTemplateState>().AsNoTracking().SingleAsync(row => row.Id == state.Id, Ct);
        Assert.Null(after.OperationId);
        // El aviso general, como el de abrir la pantalla, no frena ninguna aunque se rinda: la crea la pasada siguiente.
        Assert.Equal(targeted ? "retries_exhausted" : null, after.ReviewReason);
        Assert.Equal(targeted, after.IsUnowned);
        Assert.Equal(targeted ? 0 : 1, templates.Created.Count(row => row.WabaId == missing));
    }

    /// <summary>
    /// Meta puede aprobar una plantilla antes de que se guarde su alta, y ese aviso se descarta mientras está en curso. El aviso de
    /// recuperación llega a los tres minutos: aunque el alta ya terminó, relee la cuenta y la muestra aprobada sin esperar a mañana.
    /// </summary>
    [Fact]
    public async Task The_notice_of_a_template_already_created_reads_its_status_again()
    {
        var templates = new FakeTemplates();
        var queue = new TemplateNotices();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.RemoveAll<IMessageQueue>().AddSingleton<IMessageQueue>(queue)));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        queue.Sent.Clear();
        using (var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates",
            new { name = "Cita", category = "Utility", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, Ct))
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var notice = Assert.Single(queue.Sent, sent => sent.TenantId == tenantId);
        Assert.NotNull(notice.OperationId);
        var waba = "waba-" + number;
        templates.Accounts[waba] = [new("1", "cita", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null)];

        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var states = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppTemplateState>().AsNoTracking().Where(row => row.WabaId == waba);
        Assert.Equal(WhatsAppTemplateStatus.Pending, (await states.SingleAsync(Ct)).Status);
        Assert.True((await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<SyncWhatsAppTemplates>>().ConsumeAsync(notice, Ct)).IsSuccess);

        var approved = await states.SingleAsync(Ct);
        Assert.Equal((WhatsAppTemplateStatus.Approved, false), (approved.Status, approved.IsUnowned));
        Assert.Single(templates.Created);
    }

    /// <summary>Un alta con PDF son tres pedidos a Meta. Tienen que entrar en su plazo, y el plazo en su reserva: si no, otra copia la retoma a mitad.</summary>
    [Fact]
    public void The_time_to_create_a_template_covers_its_requests_and_fits_in_its_reservation()
    {
        using var client = factory.Services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(IWhatsAppTemplateClient));

        Assert.True(WhatsAppTemplateIssuer.CreationTimeout > 3 * client.Timeout);
        Assert.True(WhatsAppTemplateIssuer.CreationTimeout < WhatsAppTemplateOperationWriter.RecoveryDelay);
    }

    /// <summary>
    /// Cada aviso retoma solo su plantilla. Si Meta no responde hasta agotar los intentos de una, la otra que la cuenta tiene
    /// pendiente sigue su curso: antes quedaban las dos en revisión, sin que nada las retomara.
    /// </summary>
    [Fact]
    public async Task A_notice_that_gives_up_leaves_the_other_pending_template_of_the_account_alone()
    {
        var templates = new FakeTemplates();
        var queue = new TemplateNotices();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.RemoveAll<IMessageQueue>().AddSingleton<IMessageQueue>(queue)));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var waba = "waba-" + number;
        templates.CreateFailures[waba] = WhatsAppErrors.NumberMetaRejected("timeout");
        queue.Sent.Clear();
        foreach (var name in new[] { "Cita", "Turno" })
        {
            using var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates",
                new { name, category = "Utility", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, Ct);
            Assert.False(created.IsSuccessStatusCode);
        }

        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var pending = await StatesAsync();
        var notices = queue.Sent.Where(notice => notice.TenantId == tenantId).ToDictionary(notice => Assert.IsType<Guid>(notice.OperationId));
        Assert.Equal(pending.Values.Select(row => Assert.IsType<Guid>(row.OperationId)).Order(), notices.Keys.Order());

        await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<SyncWhatsAppTemplates>>()
            .GiveUpAsync(notices[pending["cita"].OperationId!.Value], Ct);

        var after = await StatesAsync();
        Assert.Equal("retries_exhausted", after["cita"].ReviewReason);
        Assert.Null(after["turno"].ReviewReason);
        Assert.Equal(pending["turno"].OperationId, after["turno"].OperationId);

        Task<Dictionary<string, WhatsAppTemplateState>> StatesAsync() => scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppTemplateState>().AsNoTracking().Where(row => row.WabaId == waba).ToDictionaryAsync(row => row.MetaName, Ct);
    }

    private sealed class TemplateNotices : IMessageQueue
    {
        public ConcurrentQueue<SyncWhatsAppTemplates> Sent { get; } = new();

        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage
        {
            if (message is SyncWhatsAppTemplates notice) Sent.Enqueue(notice);
            return Task.CompletedTask;
        }

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage => SendAsync(message, cancellationToken);
    }

    [Fact]
    public async Task Lost_delete_response_never_targets_another_language_or_a_replacement()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        var account = "waba-" + number;
        using var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates",
            new { name = "Cita", category = "Utility", language = "es-AR", body = "Hola", variables = Array.Empty<object>() }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var row = await WhatsAppAttentionJourney.JsonAsync(created, Ct);
        var original = new WhatsAppMetaTemplate("1", "cita", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null);
        var foreign = original with { MetaTemplateId = "2", MetaLanguage = "en_US" };
        templates.Accounts[account] = [original, foreign];
        await SyncOrganizationAsync(host, tenantId);
        templates.DeleteFailures[account] = WhatsAppErrors.NumberMetaRejected("timeout");
        using var deleted = await owner.DeleteAsync(
            $"/api/organization/whatsapp/templates/{row.GetProperty("id").GetGuid()}?version={row.GetProperty("version").GetUInt32()}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Single(templates.Deleted);
        templates.DeleteFailures.Clear();
        templates.Accounts[account] = [original with { MetaTemplateId = "3" }, foreign];
        await SyncOrganizationAsync(host, tenantId);
        Assert.Single(templates.Deleted);
        await using var scope = host.Services.CreateAsyncScope();
        var states = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppTemplateState>()
            .AsNoTracking().Where(state => state.WabaId == account).ToListAsync(Ct);
        Assert.Equal(2, states.Count);
        Assert.All(states, state => Assert.True(state.IsUnowned));
        Assert.Contains(states, state => state.MetaTemplateId == "3" && state.ReviewReason == "identity_changed");
    }

    [Fact]
    public async Task A_transient_failure_creating_a_missing_variant_reaches_the_consumer()
    {
        var templates = new FakeTemplates();
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var (missing, _) = await TemplateMissingInSecondAccountAsync(owner, templates);
        templates.CreateFailures[missing] = WhatsAppErrors.NumberMetaRejected("timeout");
        Assert.True((await ConsumeOrganizationAsync(host, tenantId)).IsFailure);
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var state = await db.Set<WhatsAppTemplateState>().AsNoTracking().SingleAsync(row => row.WabaId == missing, Ct);
        Assert.True(state.IsUnowned);
        Assert.NotNull(state.OperationId);
        templates.CreateFailures.Clear();
        templates.Accounts[missing] =
        [
            new("200", "aviso_envio", "es_AR", WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, null)
                { HeaderRead = true, Body = "Hola {{1}}, tu pedido salió." },
        ];
        var consumer = scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<SyncWhatsAppTemplates>>();
        var message = new SyncWhatsAppTemplates(tenantId, [state.SourceChannelId!.Value]) { OperationId = state.OperationId };
        Assert.True((await consumer.ConsumeAsync(message, Ct)).IsSuccess);
        Assert.True((await consumer.ConsumeAsync(message, Ct)).IsSuccess);
        var recovered = await db.Set<WhatsAppTemplateState>().AsNoTracking().SingleAsync(row => row.Id == state.Id, Ct);
        // Un timeout también puede ocurrir antes del POST. Ni siquiera un cuerpo idéntico acredita titularidad.
        Assert.True(recovered.IsUnowned);
        Assert.Null(recovered.OperationId);
        Assert.Equal("ownership_unconfirmed", recovered.ReviewReason);
        Assert.DoesNotContain(templates.Created, item => item.WabaId == missing);
    }

    [Fact]
    public async Task The_daily_pass_skips_accounts_with_nothing_pending_and_opening_the_screen_syncs_once()
    {
        var client = new CountingTemplateClient();
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var host = WhatsAppAttentionJourney.Host(isolated, new FakeGraph(), settings: new Dictionary<string, string>
        {
            // La cola de WhatsApp la atiende solo una copia que procesa en segundo plano.
            ["WhatsApp:ProcessInboundInBackground"] = "true",
        }).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppTemplateClient>();
                services.AddSingleton<IWhatsAppTemplateClient>(client);
            }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var waba = "waba-" + number;

        // Conectar la cuenta pide su sincronización sin esperar la pasada diaria.
        await ListedAsync(client, waba, 1);

        await SyncOnceAsync(host);
        Assert.Equal(1, client.ListCount(waba));

        for (var visit = 0; visit < 3; visit++)
        {
            using var list = await owner.GetAsync("/api/organization/whatsapp/templates", Ct);
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        }

        await ListedAsync(client, waba, 2);
        await Task.Delay(500, Ct);
        Assert.Equal(2, client.ListCount(waba));
    }

    /// <summary>
    /// La pasada del día la puede tomar una copia que no atiende WhatsApp en segundo plano, o que no abre las claves de las demás. No le
    /// pregunta a Meta: lo deja dicho en el registro y le pasa cada cuenta pendiente a la cola, de donde la toma una copia habilitada.
    /// </summary>
    [Theory]
    [InlineData(false, true, "background processing is off in this copy")]
    [InlineData(true, false, "the key ring of this copy does not match")]
    public async Task A_copy_that_cannot_run_the_daily_pass_hands_each_pending_account_to_the_queue(bool processes, bool keysMatch, string reason)
    {
        var client = new CountingTemplateClient();
        await using var host = HostWith(factory, client);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (tenantId, wabaA, wabaB) = await TemplateMissingInSecondAccountAsync(factory, host, owner);
        var before = await NoticesAsync();
        var listed = (client.ListCount(wabaA), client.ListCount(wabaB));

        var logs = new CapturedLogs();
        await using (var unable = HostWith(factory, client, processes).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IKeyRingReadiness>(new FixedKeyRing(keysMatch));
            services.AddSingleton<ILoggerProvider>(logs);
        })))
        {
            var result = await unable.Services.GetRequiredService<WhatsAppTemplateSyncJob>().RunAsync(Ct);
            Assert.Equal(JobRunOutcome.Skipped, result.Outcome);
            Assert.Equal(processes ? JobRunReason.KeyRingMismatch : JobRunReason.ProcessingDisabled, result.Reason);
            Assert.True(result.Affected >= 2);
        }

        Assert.Equal(listed, (client.ListCount(wabaA), client.ListCount(wabaB)));
        Assert.Single(logs.Records, record => record.Text.Contains(reason, StringComparison.Ordinal));

        // Una copia habilitada toma los avisos y hace lo mismo que la pasada: relee cada cuenta y crea lo que falta.
        var handed = (await NoticesAsync()).Skip(before.Count).ToArray();
        Assert.Equal(2, handed.Length);
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var consumer = scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<SyncWhatsAppTemplates>>();
        foreach (var message in handed)
        {
            // Con la hora del pedido deja de insistir a los pocos minutos: mañana hay otra pasada.
            Assert.NotNull(message.RequestedAtUtc);
            Assert.True((await consumer.ConsumeAsync(message, Ct)).IsSuccess);
        }

        Assert.Equal((listed.Item1 + 1, listed.Item2 + 1), (client.ListCount(wabaA), client.ListCount(wabaB)));
        Assert.Single(client.Created, waba => waba == wabaB);

        // Solo los generales: cada alta deja además el suyo, para más tarde.
        async Task<IReadOnlyList<SyncWhatsAppTemplates>> NoticesAsync() =>
            [.. (await ScheduledNotices.ListAsync<SyncWhatsAppTemplates>(factory, "whatsapp.sync-templates",
                message => message.TenantId == tenantId && message.OperationId is null, Ct)).Select(notice => notice.Message)];
    }

    [Fact]
    public async Task A_number_disconnected_while_meta_lists_its_account_receives_no_new_template()
    {
        var client = new CountingTemplateClient();
        await using var host = HostWith(factory, client);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (tenantId, _, wabaB) = await TemplateMissingInSecondAccountAsync(factory, host, owner);
        client.DuringList = async waba =>
        {
            if (waba != wabaB) return;
            await using var scope = host.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>()
                .Where(channel => channel.WabaId == wabaB)
                .ExecuteUpdateAsync(set => set.SetProperty(channel => channel.Status, WhatsAppNumberStatus.Disconnected), Ct));
        };

        await SyncOrganizationAsync(host, tenantId);

        Assert.Empty(client.Created);
    }

    [Fact]
    public async Task A_passing_error_of_meta_fails_the_message_and_a_rejected_token_does_not()
    {
        var client = new CountingTemplateClient();
        await using var host = HostWith(factory, client);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (tenantId, wabaA, wabaB) = await TemplateMissingInSecondAccountAsync(factory, host, owner);

        client.Unavailable[wabaA] = true;
        Assert.True((await ConsumeOrganizationAsync(host, tenantId)).IsFailure);
        // La otra cuenta no espera al reintento.
        Assert.Contains(wabaB, client.Created);

        client.Unavailable.Clear();
        client.RejectedTokens[wabaA] = true;
        await SyncOrganizationAsync(host, tenantId);
    }

    [Fact]
    public async Task The_request_claims_only_stale_accounts_and_the_consumer_syncs_only_the_ones_it_carries()
    {
        var client = new CountingTemplateClient();
        await using var host = HostWith(factory, client);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (tenantId, wabaA, wabaB) = await TemplateMissingInSecondAccountAsync(factory, host, owner);

        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var channel = (await scope.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>().ListTemplateAccountsAsync(false, Ct))
            .Single(account => account.WabaId == wabaA).ChannelId;
        Assert.True((await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<SyncWhatsAppTemplates>>()
            .ConsumeAsync(new SyncWhatsAppTemplates(tenantId, [channel]), Ct)).IsSuccess);
        Assert.Equal((1, 0), (client.ListCount(wabaA), client.ListCount(wabaB)));

        var refreshes = scope.ServiceProvider.GetRequiredService<IWhatsAppTemplateRefreshRepository>();
        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        var fresh = ("waba-fresh-" + Guid.NewGuid().ToString("N"))[..32];
        var later = ("waba-later-" + Guid.NewGuid().ToString("N"))[..32];
        IReadOnlyList<string> first = [], second = [];
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            first = await refreshes.TryClaimAsync([fresh], nowUtc, nowUtc.AddMinutes(-10), ct);
            second = await refreshes.TryClaimAsync([fresh, later], nowUtc, nowUtc.AddMinutes(-10), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.Equal([fresh], first);
        Assert.Equal([later], second);
    }

    [Fact]
    public void Dispatch_accepts_both_generations_and_old_requests_omit_the_new_field()
    {
        var reader = new DispatchMessageReader(factory.Services.GetRequiredService<QueuedMessageCatalog>());
        var legacy = new SyncWhatsAppTemplates(null, [Guid.CreateVersion7()]);
        var payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(legacy);
        Assert.DoesNotContain("OperationId", System.Text.Encoding.UTF8.GetString(payload), StringComparison.Ordinal);
        var historical = reader.Read("whatsapp.sync-templates", 1, "whatsapp", null, payload);
        Assert.Null(Assert.IsType<SyncWhatsAppTemplates>(historical.Message).OperationId);
        var current = legacy with { OperationId = Guid.CreateVersion7() };
        var delivery = reader.Read("whatsapp.sync-templates", 1, "whatsapp", null, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(current));
        Assert.Equal(current.OperationId, Assert.IsType<SyncWhatsAppTemplates>(delivery.Message).OperationId);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public async Task A_copy_with_the_inbound_switch_off_does_not_consume_the_template_sync(string processes, bool consumes)
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:ProcessInboundInBackground"] = processes,
        });
        using var _ = host.CreateClient();

        var catalog = host.Services.GetRequiredService<QueuedMessageCatalog>();
        var definition = catalog.GetRequired(typeof(SyncWhatsAppTemplates));
        Assert.Equal(ArquitecturaBaseMultitenant.Application.Models.Messaging.QueuedMessageInterruption.Retry, definition.OnInterruption);
        Assert.True(definition.RetriesFailures);
        var queue = definition.Queue;
        var listener = Assert.Single(catalog.Listeners, value => value.QueueName == queue);
        Assert.Equal(consumes, listener.IsEnabled?.Invoke(host.Services) ?? true);
    }

    private static WebApplicationFactory<Program> HostWith(ApiFactory factory, CountingTemplateClient client,
        bool processesInBackground = false) =>
        WhatsAppAttentionJourney.Host(factory, new FakeGraph(), settings: new Dictionary<string, string>
        {
            ["WhatsApp:ProcessInboundInBackground"] = processesInBackground ? "true" : "false",
        }).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppTemplateClient>();
                services.AddSingleton<IWhatsAppTemplateClient>(client);
            }));

    /// <summary>Una plantilla que ya está en la cuenta A y falta en la B, con las dos conectadas.</summary>
    private static async Task<(Guid TenantId, string WabaA, string WabaB)> TemplateMissingInSecondAccountAsync(
        ApiFactory factory, WebApplicationFactory<Program> host, HttpClient owner)
    {
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var numberA = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, numberA, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        using (var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", new
        {
            name = "Aviso Retiro",
            category = "Utility",
            language = "es-AR",
            body = "Hola {{1}}, tu pedido está listo.",
            variables = new[] { new { label = "nombre", example = "Ana" } },
        }, Ct))
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var numberB = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, numberB, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var (wabaA, wabaB) = ("waba-" + numberA, "waba-" + numberB);
        var client = (CountingTemplateClient)host.Services.GetRequiredService<IWhatsAppTemplateClient>();
        client.Accounts[wabaA] = [new("999", "aviso_retiro", "es_AR", WhatsAppTemplateStatus.Pending, WhatsAppTemplateCategory.Utility, null)];
        client.Created.Clear();
        return (tenantId, wabaA, wabaB);
    }

    [Fact]
    public async Task The_queue_retries_the_sync_that_meta_did_not_answer()
    {
        var client = new CountingTemplateClient();
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var host = HostWith(isolated, client, processesInBackground: true);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(isolated, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        client.Unavailable["waba-" + number] = true;
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        // La segunda llamada a Meta es el reintento de la cola, medio minuto después.
        await ListedAsync(client, "waba-" + number, 2);
    }

    private static async Task ListedAsync(CountingTemplateClient client, string wabaId, int times)
    {
        var deadline = TimeProvider.System.GetUtcNow().AddSeconds(90);
        while (client.ListCount(wabaId) < times)
        {
            Assert.True(TimeProvider.System.GetUtcNow() < deadline, $"Meta was asked {client.ListCount(wabaId)} times, not {times}.");
            await Task.Delay(100, Ct);
        }
    }

    /// <summary>
    /// Una plantilla creada con un número (Meta la tiene en esa cuenta) y un segundo número en otra cuenta, donde falta: Meta la
    /// lista vacía y la sincronización intenta crearla ahí.
    /// </summary>
    private static async Task<(string WabaB, Guid TemplateId)> TemplateMissingInSecondAccountAsync(HttpClient owner, FakeTemplates templates)
    {
        var numberA = WhatsAppAttentionJourney.NewNumberId();
        using (var connectedA = await WhatsAppAttentionJourney.ConnectAsync(owner, numberA, Ct))
            Assert.Equal(HttpStatusCode.Created, connectedA.StatusCode);
        using var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/templates", new
        {
            name = "Aviso Envio",
            category = "Utility",
            language = "es-AR",
            body = "Hola {{1}}, tu pedido salió.",
            variables = new[] { new { label = "nombre", example = "Ana" } },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var templateId = (await WhatsAppAttentionJourney.JsonAsync(created, Ct)).GetProperty("id").GetGuid();
        templates.Accounts["waba-" + numberA] =
            [new("1", "aviso_envio", "es_AR", WhatsAppTemplateStatus.Pending, WhatsAppTemplateCategory.Utility, null)];
        var numberB = WhatsAppAttentionJourney.NewNumberId();
        using (var connectedB = await WhatsAppAttentionJourney.ConnectAsync(owner, numberB, Ct))
            Assert.Equal(HttpStatusCode.Created, connectedB.StatusCode);
        var wabaB = "waba-" + numberB;
        templates.Accounts[wabaB] = [];
        return (wabaB, templateId);
    }

    private static Task<ScheduledJobResult> SyncOnceAsync(WebApplicationFactory<Program> host) =>
        host.Services.GetRequiredService<WhatsAppTemplateSyncJob>().RunOnceAsync(Ct);

    /// <summary>
    /// Solo la vuelta de la cuenta, sin la que crea las faltantes: el Meta de prueba acepta crear de nuevo un nombre que ya tiene,
    /// y eso taparía una plantilla propia borrada por la vuelta (el real lo rechaza y la plantilla queda ajena).
    /// </summary>
    private static async Task SyncAccountAsync(WebApplicationFactory<Program> host, Guid tenantId, string wabaId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var account = (await scope.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>().ListTemplateAccountsAsync(false, Ct))
            .First(row => row.WabaId == wabaId);
        var synced = await scope.ServiceProvider.GetRequiredService<IWhatsAppTemplateSyncService>().SyncAccountAsync(account, Ct);
        Assert.True(synced is { IsSuccess: true, Value: true });
    }

    /// <summary>Lo que pide la pantalla de plantillas: sincronizar las cuentas de la organización aunque no tengan nada pendiente.</summary>
    internal static async Task SyncOrganizationAsync(WebApplicationFactory<Program> host, Guid tenantId) =>
        Assert.True((await ConsumeOrganizationAsync(host, tenantId)).IsSuccess);

    private static async Task<Result> ConsumeOrganizationAsync(WebApplicationFactory<Program> host, Guid tenantId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var accounts = await scope.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>().ListTemplateAccountsAsync(false, Ct);
        return await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<SyncWhatsAppTemplates>>()
            .ConsumeAsync(new SyncWhatsAppTemplates(tenantId, [.. accounts.Select(account => account.ChannelId)]), Ct);
    }

    private sealed class FixedKeyRing(bool matches) : IKeyRingReadiness
    {
        public Task<bool> MatchesAsync(CancellationToken cancellationToken) => Task.FromResult(matches);
    }

    private sealed class FailingStateGate
    {
        public string? WabaId { get; set; }
    }

    private sealed class GuardedTemplateStateRepository(IWhatsAppTemplateStateRepository inner, FailingStateGate gate)
        : IWhatsAppTemplateStateRepository
    {
        public Task LockAsync(string wabaId, CancellationToken ct)
        {
            if (wabaId == gate.WabaId) throw new InvalidOperationException("Simulated persistence failure for single WABA.");
            return inner.LockAsync(wabaId, ct);
        }

        public Task<IReadOnlyList<WhatsAppTemplateState>> ListAsync(string wabaId, CancellationToken ct) => inner.ListAsync(wabaId, ct);
        public void Add(WhatsAppTemplateState state) => inner.Add(state);
        public void Remove(WhatsAppTemplateState state) => inner.Remove(state);
    }

    private sealed class CountingTemplateClient : IWhatsAppTemplateClient
    {
        private readonly ConcurrentDictionary<string, int> _listCounts = new(StringComparer.Ordinal);
        public ConcurrentDictionary<string, IReadOnlyList<WhatsAppMetaTemplate>> Accounts { get; } = new(StringComparer.Ordinal);
        /// <summary>Las cuentas cuyo token Meta rechaza con 190 al listar.</summary>
        public ConcurrentDictionary<string, bool> RejectedTokens { get; } = new(StringComparer.Ordinal);
        /// <summary>Corre mientras Meta responde el listado de una cuenta: lo que pasa a la par de la vuelta.</summary>
        public Func<string, Task>? DuringList { get; set; }

        public int ListCount(string wabaId) => _listCounts.GetValueOrDefault(wabaId);

        public Task<Result<int?>> GetMessagingLimitAsync(string phoneNumberId, string token, CancellationToken ct) =>
            Task.FromResult(Result.Success<int?>(null));

        /// <summary>Las cuentas en las que se pidió crear una plantilla.</summary>
        public ConcurrentQueue<string> Created { get; } = new();
        /// <summary>Las cuentas cuyo listado falla con un error pasajero de Meta.</summary>
        public ConcurrentDictionary<string, bool> Unavailable { get; } = new(StringComparer.Ordinal);

        public Task<Result<WhatsAppMetaTemplate>> CreateAsync(string wabaId, string token, WhatsAppTemplateSubmission submission, CancellationToken ct)
        {
            Created.Enqueue(wabaId);
            return Task.FromResult(Result.Success(new WhatsAppMetaTemplate("999", submission.MetaName, submission.MetaLanguage,
                WhatsAppTemplateStatus.Pending, submission.Category, null)));
        }

        public Task<Result> DeleteAsync(string wabaId, string token, string metaName, string metaTemplateId, CancellationToken ct) =>
            Task.FromResult(Result.Success());

        public async Task<Result<IReadOnlyList<WhatsAppMetaTemplate>>> ListAsync(string wabaId, string token, CancellationToken ct)
        {
            _listCounts.AddOrUpdate(wabaId, 1, static (_, current) => current + 1);
            if (DuringList is { } during) await during(wabaId);
            if (Unavailable.ContainsKey(wabaId))
                return Result.Failure<IReadOnlyList<WhatsAppMetaTemplate>>(WhatsAppErrors.NumberMetaRejected("131000"));
            if (RejectedTokens.ContainsKey(wabaId))
                return Result.Failure<IReadOnlyList<WhatsAppMetaTemplate>>(WhatsAppErrors.NumberMetaRejected("190"));
            return Result.Success(Accounts.TryGetValue(wabaId, out var rows) ? rows : (IReadOnlyList<WhatsAppMetaTemplate>)[]);
        }
    }
}
