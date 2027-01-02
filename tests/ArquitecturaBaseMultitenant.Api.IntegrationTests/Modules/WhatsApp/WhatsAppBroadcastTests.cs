using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// B6 de la E11, difusiones: solo con una Marketing aprobada y solo a quienes aceptan promociones, con el costo de la tarifa
/// vigente; respetan el tope de Meta; quien se da de baja entre programar y enviar no recibe; contestar cuenta como respuesta
/// y «No recibir más» da de baja. Una programada se cancela; una enviada, no. En la conversación sale una plantilla aprobada
/// (Marketing solo a quien acepta) y una pendiente no se puede usar.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class WhatsAppBroadcastTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_broadcast_reaches_only_who_accepts_at_send_time_and_follows_replies_and_unsubscribes()
    {
        var templates = new FakeTemplates();
        await using var host = MetaHost(new FakeMeta(), templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct)) Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var wabaId = "waba-" + phoneNumberId;
        var promo = await TemplateAsync(owner, "Promo de la semana", "Marketing", "Hola, esta semana tenés {{1}} de descuento.");
        var notice = await TemplateAsync(owner, "Aviso de turno", "Utility", "Tu turno es el {{1}}.");
        var pending = await TemplateAsync(owner, "Todavía pendiente", "Utility", "Hola.");
        foreach (var name in new[] { "promo_de_la_semana", "aviso_de_turno" })
            await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, wabaId, "message_template_status_update",
                new { @event = "APPROVED", message_template_id = name == "aviso_de_turno" ? 2L : 1L, message_template_name = name, message_template_language = "es_AR", reason = "NONE" });

        // Tres clientes escriben: dos aceptan promociones (uno con la etiqueta vip) y uno no contestó.
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto, caro) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        foreach (var phone in new[] { ana, beto, caro }) await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, phone, "Hola", Ct);
        var anaId = await ConsentAsync(owner, ana, "Accepted", ["vip"]);
        var betoId = await ConsentAsync(owner, beto, "Accepted", []);

        var estimate = await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/broadcasts/estimate?templateId={promo}&kind=AllAccepting", Ct));
        Assert.Equal((2, "AR"), (estimate.GetProperty("recipients").GetInt32(), estimate.GetProperty("country").GetString()));
        Assert.Equal((0.12m, "USD"), Money(estimate.GetProperty("estimatedCost")));
        Assert.Equal(1, (await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/broadcasts/estimate?templateId={promo}&kind=Tag&tag=vip", Ct)))
            .GetProperty("recipients").GetInt32());
        await ProblemAsync(owner.GetAsync($"/api/organization/whatsapp/broadcasts/estimate?templateId={promo}&kind=Tag&tag=nadie", Ct),
            HttpStatusCode.BadRequest, WhatsAppErrors.BroadcastNoRecipientsCode);
        await ProblemAsync(owner.GetAsync($"/api/organization/whatsapp/broadcasts/estimate?templateId={notice}&kind=AllAccepting", Ct),
            HttpStatusCode.Conflict, WhatsAppErrors.TemplateNotApprovedCode);
        var option = Assert.Single((await JsonAsync(await owner.GetAsync("/api/organization/whatsapp/broadcasts/template-options", Ct)))
            .GetProperty("items").EnumerateArray());
        Assert.Equal((promo, (0.06m, "USD")), (option.GetProperty("templateId").GetGuid(), Money(option.GetProperty("estimatedCost"))));

        // Una programada para mañana se cancela; ya cancelada, no.
        var later = await CreateAsync(owner, promo, host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(1));
        Assert.Equal(("Scheduled", 2), (later.GetProperty("status").GetString(), later.GetProperty("recipients").GetInt32()));
        Assert.Equal(["20%"], later.GetProperty("variables").EnumerateArray().Select(value => value.GetString()));
        var cancelled = await JsonAsync(await WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/broadcasts/{later.GetProperty("id").GetGuid()}/cancel",
            new { version = later.GetProperty("version").GetUInt32() }, Ct));
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        await ProblemAsync(WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/broadcasts/{later.GetProperty("id").GetGuid()}/cancel",
            new { version = cancelled.GetProperty("version").GetUInt32() }, Ct), HttpStatusCode.Conflict, WhatsAppErrors.BroadcastNotCancellableCode);

        // Una que sale ya: Beto deja de aceptar antes de que salga; mientras Meta no dice el tope, espera y lo pregunta de nuevo.
        var now = await CreateAsync(owner, promo, null);
        var nowId = now.GetProperty("id").GetGuid();
        await ConsentAsync(owner, beto, "Declined", []);
        templates.MessagingLimitFailure = WhatsAppErrors.NumberMetaRejected("100");
        await DispatchAsync(host);
        Assert.Equal("Scheduled", (await DetailAsync(owner, nowId)).GetProperty("broadcast").GetProperty("status").GetString());
        templates.MessagingLimitFailure = null;
        await DispatchAsync(host, LimitRetry);
        var sent = (await OutboxAsync(host)).Where(message => message.TemplateName == "promo_de_la_semana").ToArray();
        var toAna = Assert.Single(sent);
        Assert.Equal((ana, "es_AR", BotButtons.Unsubscribe), (toAna.To, toAna.Language, toAna.QuickReplyPayload));
        Assert.Equal(["20%"], toAna.BodyParameters);
        var detail = await DetailAsync(owner, nowId);
        Assert.Equal("Sending", detail.GetProperty("broadcast").GetProperty("status").GetString());
        Assert.Equal([(anaId, "Queued"), (betoId, "Unsubscribed")], Recipients(detail).OrderBy(value => value.Item1 == betoId));
        // Beto se salteó: no cuenta como enviado.
        Assert.Equal((0, 1), (detail.GetProperty("broadcast").GetProperty("sent").GetInt32(),
            detail.GetProperty("broadcast").GetProperty("unsubscribed").GetInt32()));

        // Una difusión es un aviso: sale después de lo que contesta, en el turno de su organización (KAN-113). Si la cola no
        // sabe si salió, el destinatario dice «Sin confirmar» y no cuenta como enviado ni como «No llegó» (decisión 255).
        var queued = Assert.Single(await QueuedAsync(host), value => value.Message.TemplateName == "promo_de_la_semana");
        Assert.Equal((OutboxPriority.Notice, (Guid?)tenantId), (queued.Row.Priority, queued.Row.TenantId));
        await OutboxRows.SetStatusAsync(host.Services, queued.Row.Id, OutboxStatus.Uncertain, Ct);
        var unconfirmed = await DetailAsync(owner, nowId);
        Assert.Contains((anaId, "Uncertain"), Recipients(unconfirmed));
        // Ni el «Sin confirmar» ni el salteado cuentan en sent.
        Assert.Equal((0, 0, 1, 0), (unconfirmed.GetProperty("broadcast").GetProperty("delivered").GetInt32(),
            unconfirmed.GetProperty("broadcast").GetProperty("failed").GetInt32(), unconfirmed.GetProperty("broadcast").GetProperty("uncertain").GetInt32(),
            unconfirmed.GetProperty("broadcast").GetProperty("sent").GetInt32()));
        var listed = Assert.Single((await JsonAsync(owner.GetAsync("/api/organization/whatsapp/broadcasts?status=Sending", Ct))).GetProperty("broadcasts")
            .GetProperty("items").EnumerateArray());
        Assert.Equal((nowId, 0, 0, 1, 0), (listed.GetProperty("id").GetGuid(), listed.GetProperty("delivered").GetInt32(),
            listed.GetProperty("failed").GetInt32(), listed.GetProperty("uncertain").GetInt32(), listed.GetProperty("sent").GetInt32()));
        Assert.Equal(anaId, Assert.Single((await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/broadcasts/{nowId}?status=Uncertain", Ct)))
            .GetProperty("recipients").GetProperty("items").EnumerateArray()).GetProperty("contactId").GetGuid());
        await OutboxRows.SetStatusAsync(host.Services, queued.Row.Id, OutboxStatus.Pending, Ct);
        await DeliverAsync(host);
        Assert.Equal("Sent", Status(await DetailAsync(owner, nowId)));

        // Ana contesta: respondió. Después toca «No recibir más»: se da de baja y el bot lo confirma.
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, ana, "¿Hasta cuándo?", Ct);
        Assert.Contains((anaId, "Replied"), Recipients(await DetailAsync(owner, nowId)));
        var replied = (await DetailAsync(owner, nowId)).GetProperty("broadcast");
        Assert.Equal((1, 1), (replied.GetProperty("replied").GetInt32(), replied.GetProperty("sent").GetInt32()));
        await ButtonAsync(host, anonymous, phoneNumberId, ana, BotButtons.Unsubscribe);
        var afterUnsubscribe = await DetailAsync(owner, nowId);
        Assert.Contains((anaId, "Unsubscribed"), Recipients(afterUnsubscribe));
        Assert.Equal(2, afterUnsubscribe.GetProperty("broadcast").GetProperty("unsubscribed").GetInt32());
        Assert.Equal("Unsubscribed", (await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/contacts/{anaId}", Ct))).GetProperty("consent").GetString());
        var confirmation = Assert.Single(await QueuedAsync(host), value => value.Message.To == ana
            && value.Message.Body?.Contains("promociones", StringComparison.Ordinal) == true);
        // La confirmación del bot contesta: va con prioridad, en el mismo chat que la difusión a Ana y en el turno de la organización.
        Assert.Equal((OutboxPriority.Reply, queued.Row.OrderingKey, (Guid?)tenantId),
            (confirmation.Row.Priority, confirmation.Row.OrderingKey, confirmation.Row.TenantId));
        var tab = Assert.Single((await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/contacts/{anaId}/broadcasts", Ct))).GetProperty("items").EnumerateArray());
        Assert.Equal((nowId, "Unsubscribed"), (tab.GetProperty("broadcastId").GetGuid(), tab.GetProperty("status").GetString()));
        await ProblemAsync(WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/broadcasts/{nowId}/cancel",
            new { version = afterUnsubscribe.GetProperty("broadcast").GetProperty("version").GetUInt32() }, Ct), HttpStatusCode.Conflict,
            WhatsAppErrors.BroadcastNotCancellableCode);

        // En la conversación de Caro (no aceptó promociones) solo se ofrece la Utility; sale con sus valores y una pendiente no.
        var caroChat = Assert.Single((await JsonAsync(await owner.GetAsync(
            $"/api/organization/whatsapp/customers/conversations?search={Uri.EscapeDataString(caro)}", Ct))).GetProperty("conversations")
            .GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var options = (await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/customers/conversations/{caroChat}/template-options", Ct)))
            .GetProperty("items").EnumerateArray().Select(value => value.GetProperty("templateId").GetGuid()).ToArray();
        Assert.Equal([notice], options);
        await ProblemAsync(WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/customers/conversations/{caroChat}/templates",
            new { templateId = promo, variables = new[] { "20%" } }, Ct), HttpStatusCode.Conflict, WhatsAppErrors.TemplateNotApprovedCode);
        await ProblemAsync(WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/customers/conversations/{caroChat}/templates",
            new { templateId = pending, variables = Array.Empty<string>() }, Ct), HttpStatusCode.Conflict, WhatsAppErrors.TemplateNotApprovedCode);
        using var withTemplate = await WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/customers/conversations/{caroChat}/templates",
            new { templateId = notice, variables = new[] { "lunes 20" } }, Ct);
        Assert.Equal(HttpStatusCode.Created, withTemplate.StatusCode);
        var message = await WhatsAppAttentionJourney.JsonAsync(withTemplate, Ct);
        Assert.Equal(("Template", "Tu turno es el lunes 20."), (message.GetProperty("kind").GetString(), message.GetProperty("text").GetString()));
        var toCaro = Assert.Single(await OutboxAsync(host), value => value.To == caro && value.TemplateName == "aviso_de_turno");
        // Lo que manda quien atiende contesta, y desde la bandeja de la organización: en su turno.
        var toCaroRow = Assert.Single(await QueuedAsync(host), value => value.Message.To == caro && value.Message.TemplateName == "aviso_de_turno").Row;
        Assert.Equal((OutboxPriority.Reply, (Guid?)tenantId), (toCaroRow.Priority, toCaroRow.TenantId));
        Assert.Equal(["lunes 20"], toCaro.BodyParameters);
        Assert.Null(toCaro.QuickReplyPayload);

        // Otra organización no ve ni cancela una difusión ajena.
        using var other = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, other, Ct);
        using (var foreign = await other.GetAsync($"/api/organization/whatsapp/broadcasts/{nowId}", Ct)) Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(0, (await JsonAsync(other.GetAsync("/api/organization/whatsapp/broadcasts", Ct))).GetProperty("broadcasts").GetProperty("totalCount").GetInt32());
        await ProblemAsync(WhatsAppAttentionJourney.PostAsync(other, $"/api/organization/whatsapp/broadcasts/{later.GetProperty("id").GetGuid()}/cancel",
            new { version = cancelled.GetProperty("version").GetUInt32() }, Ct), HttpStatusCode.NotFound, WhatsAppErrors.BroadcastNotFoundCode);
    }

    // Decisión 264: las tablas de WhatsApp ordenan por cada columna con un dato, en los dos sentidos, con lo vacío al final y
    // un estado por su circuito; una columna que no está en la lista es un 400.
    [Fact]
    public async Task Every_whatsapp_table_sorts_by_its_columns_with_empty_values_last()
    {
        var templates = new FakeTemplates();
        await using var host = SignalHost(templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct)) Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var promo = await TemplateAsync(owner, "Promo ordenada", "Marketing", "Hola, esta semana tenés {{1}} de descuento.");
        await TemplateAsync(owner, "Aviso ordenado", "Utility", "Tu turno es el {{1}}.");
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + phoneNumberId, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 1L, message_template_name = "promo_ordenada", message_template_language = "es_AR", reason = "NONE" });
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto, caro) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        foreach (var phone in new[] { ana, beto, caro }) await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, phone, "Hola", Ct);
        var anaId = await ConsentAsync(owner, ana, "Accepted", []);
        var betoId = await ConsentAsync(owner, beto, "Declined", []);
        var caroId = Assert.Single(await IdsAsync(owner, $"contacts?search={Uri.EscapeDataString(caro)}", "contacts"));
        var scheduled = (await CreateAsync(owner, promo, host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(1)))
            .GetProperty("id").GetGuid();
        var sent = (await CreateAsync(owner, promo, null)).GetProperty("id").GetGuid();
        await DispatchAsync(host);

        // El consentimiento, por su circuito (acepta, no acepta, sin respuesta) y no por su nombre.
        Assert.Equal([anaId, betoId, caroId], await IdsAsync(owner, "contacts?sort=consent", "contacts"));
        Assert.Equal([caroId, betoId, anaId], await IdsAsync(owner, "contacts?sort=-consent", "contacts"));
        // Entregados: la programada todavía no salió (la raya) y va al final en los dos sentidos.
        Assert.Equal([sent, scheduled], await IdsAsync(owner, "broadcasts?sort=delivered", "broadcasts"));
        Assert.Equal([sent, scheduled], await IdsAsync(owner, "broadcasts?sort=-delivered", "broadcasts"));
        // El estado de una difusión, por su circuito: programada antes que enviada.
        Assert.Equal([scheduled, sent], await IdsAsync(owner, "broadcasts?sort=status", "broadcasts"));

        foreach (var (path, fields) in new[]
        {
            ("contacts", WhatsAppContactListRequest.SortableFields),
            ("broadcasts", WhatsAppBroadcastListRequest.SortableFields),
            ($"broadcasts/{sent}", WhatsAppBroadcastDetailRequest.SortableFields),
            ("templates", WhatsAppTemplateListRequest.SortableFields),
            ("teams", WhatsAppTeamListRequest.SortableFields),
        })
        {
            foreach (var sort in fields.SelectMany(field => new[] { field, "-" + field }))
            {
                using var response = await owner.GetAsync($"/api/organization/whatsapp/{path}?sort={sort}", Ct);
                Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}?sort={sort}: {(int)response.StatusCode}");
            }
        }

        await ProblemAsync(owner.GetAsync("/api/organization/whatsapp/contacts?sort=tags", Ct), HttpStatusCode.BadRequest, "Validation.Failed");
    }

    [Fact]
    public async Task A_broadcast_waits_while_the_whatsapp_module_is_disabled_and_another_organization_keeps_sending()
    {
        await using var host = SignalHost(templates: new FakeTemplates());
        using var ownerA = WhatsAppAttentionJourney.Client(host);
        var (_, tenantA) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerA, Ct);
        using var ownerB = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerB, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);

        var (ana, beto) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        var broadcastA = await StageDueBroadcastAsync(host, ownerA, anonymous, "Promo pausa", "promo_pausa", ana);
        var broadcastB = await StageDueBroadcastAsync(host, ownerB, anonymous, "Promo activa", "promo_activa", beto);

        // Se apaga WhatsApp solo en la organización A: su difusión espera sin cancelarse y B sigue enviando.
        await SetModuleEnabledAsync(host, tenantA, false);
        await DispatchAsync(host);

        Assert.Equal("Sending", (await DetailAsync(ownerB, broadcastB)).GetProperty("broadcast").GetProperty("status").GetString());
        Assert.Contains(await OutboxAsync(host), message => message.To == beto && message.TemplateName == "promo_activa");
        Assert.DoesNotContain(await OutboxAsync(host), message => message.To == ana && message.TemplateName == "promo_pausa");

        // Al volver a prender el módulo, la difusión de A seguía programada y sale sola.
        await SetModuleEnabledAsync(host, tenantA, true);
        Assert.Equal("Scheduled", (await DetailAsync(ownerA, broadcastA)).GetProperty("broadcast").GetProperty("status").GetString());
        await DispatchAsync(host);
        Assert.Equal("Sending", (await DetailAsync(ownerA, broadcastA)).GetProperty("broadcast").GetProperty("status").GetString());
        Assert.Contains(await OutboxAsync(host), message => message.To == ana && message.TemplateName == "promo_pausa");
    }

    [Fact]
    public async Task Queued_broadcast_messages_never_reach_meta_while_the_module_is_off_and_each_recipient_gets_one_when_it_is_back()
    {
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var ownerA = WhatsAppAttentionJourney.Client(host);
        var (_, tenantA) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerA, Ct);
        using var ownerB = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, ownerB, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto, caro) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        var broadcastA = await StageDueBroadcastAsync(host, ownerA, anonymous, "Promo en cola", "promo_en_cola", ana, beto);
        await StageDueBroadcastAsync(host, ownerB, anonymous, "Promo vecina", "promo_vecina", caro);

        // Las dos difusiones quedan enteras en la cola, y Plataforma apaga WhatsApp de A antes de que salgan.
        await DispatchAsync(host);
        Assert.Equal("Sending", Status(await DetailAsync(ownerA, broadcastA)));
        await SetModuleEnabledAsync(host, tenantA, false);

        // Corre la cola: lo de A no llega a Meta y lo de B sale.
        await DeliverAsync(host);
        Assert.Equal((0, 0, 1), (meta.Count(ana, "promo_en_cola"), meta.Count(beto, "promo_en_cola"), meta.Count(caro, "promo_vecina")));

        // El aviso del módulo apagado saca de la cola lo de A, y no sale nada.
        await DispatchAsync(host);
        await DeliverAsync(host);
        Assert.Equal((0, 0), (meta.Count(ana, "promo_en_cola"), meta.Count(beto, "promo_en_cola")));

        // Apagado, sus rutas dan 404; al prenderlo, la difusión estaba en pausa, con sus destinatarios pendientes.
        await SetModuleEnabledAsync(host, tenantA, true);
        var paused = await DetailAsync(ownerA, broadcastA);
        Assert.Equal("Sending", Status(paused));
        Assert.All(Recipients(paused), recipient => Assert.Equal("Pending", recipient.Item2));

        // Sigue sola: cada destinatario recibe uno, una sola vez.
        await DispatchAsync(host);
        await DeliverAsync(host);
        await DispatchAsync(host);
        await DeliverAsync(host);
        Assert.Equal((1, 1, 1), (meta.Count(ana, "promo_en_cola"), meta.Count(beto, "promo_en_cola"), meta.Count(caro, "promo_vecina")));
        var resumed = await DetailAsync(ownerA, broadcastA);
        Assert.Equal("Sent", Status(resumed));
        Assert.All(Recipients(resumed), recipient => Assert.Equal("Sent", recipient.Item2));
    }

    [Fact]
    public async Task Blocked_channel_pauses_queued_broadcast_with_metadata_and_manual_resume_finishes_delivery()
    {
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var pn = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, pn, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var channelNode = await WhatsAppAttentionJourney.JsonAsync(connected, Ct);
        var channelId = channelNode.GetProperty("id").GetGuid();

        var templateId = await TemplateAsync(owner, "Promo pausa canal", "Marketing", "Hola, tenés {{1}} de descuento.");
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + pn, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 1L, message_template_name = "promo_pausa_canal", message_template_language = "es_AR", reason = "NONE" });

        var ana = WhatsAppAttentionJourney.NewPhone();
        var beto = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, pn, ana, "Hola", Ct);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, pn, beto, "Hola", Ct);
        await ConsentAsync(owner, ana, "Accepted", []);
        await ConsentAsync(owner, beto, "Accepted", []);

        var broadcastId = (await CreateAsync(owner, templateId, null)).GetProperty("id").GetGuid();
        await DispatchAsync(host);

        // El canal pasa a ReconnectRequired antes de que salga el outbox -> DeliverAsync posterga y DispatchAsync pausa.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var channel = await db.Set<WhatsAppChannel>().SingleAsync(c => c.Id == channelId, ct);
                Assert.True(channel.MarkReconnectRequired());
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                    AuditActorKind.System, Guid.Empty, tenantId, "WhatsApp broadcast reconnect fixture",
                    services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        await DeliverAsync(host);
        Assert.Equal((0, 0), (meta.Count(ana, "promo_pausa_canal"), meta.Count(beto, "promo_pausa_canal")));

        await DispatchAsync(host);
        var pausedList = await JsonAsync(owner.GetAsync("/api/organization/whatsapp/broadcasts", Ct));
        Assert.Equal(1, pausedList.GetProperty("paused").GetInt32());

        var pausedDetail = await DetailAsync(owner, broadcastId);
        var bNode = pausedDetail.GetProperty("broadcast");
        var version = bNode.GetProperty("version").GetUInt32();
        Assert.Equal("Paused", bNode.GetProperty("status").GetString());
        Assert.Equal("ChannelReconnectRequired", bNode.GetProperty("pause").GetProperty("reason").GetString());
        Assert.False(bNode.GetProperty("pause").GetProperty("canResume").GetBoolean());
        Assert.All(Recipients(pausedDetail), recipient => Assert.Equal("Pending", recipient.Item2));

        // Intentar reanudar mientras sigue bloqueado -> 409.
        using (var rejectedResume = await WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/broadcasts/{broadcastId}/resume",
            new { version }, Ct))
        {
            Assert.Equal(HttpStatusCode.Conflict, rejectedResume.StatusCode);
            Assert.Equal(WhatsAppErrors.ConversationReconnectRequiredCode,
                (await WhatsAppAttentionJourney.JsonAsync(rejectedResume, Ct)).GetProperty("code").GetString());
        }

        // Reconectar el número habilita canResume y POST /resume envía una sola vez a cada destinatario.
        using (var reconnected = await WhatsAppAttentionJourney.ConnectAsync(owner, pn, Ct))
            Assert.Equal(HttpStatusCode.Created, reconnected.StatusCode);
        Assert.True((await DetailAsync(owner, broadcastId)).GetProperty("broadcast").GetProperty("pause").GetProperty("canResume").GetBoolean());

        using var resumed = await WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/broadcasts/{broadcastId}/resume",
            new { version }, Ct);
        Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        Assert.Equal("Sending", (await WhatsAppAttentionJourney.JsonAsync(resumed, Ct)).GetProperty("status").GetString());

        await DispatchAsync(host);
        await DeliverAsync(host);
        Assert.Equal((1, 1), (meta.Count(ana, "promo_pausa_canal"), meta.Count(beto, "promo_pausa_canal")));

        // Otra difusión pausada también puede cancelarse desde Paused.
        var secondId = (await CreateAsync(owner, templateId, null)).GetProperty("id").GetGuid();
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var channel = await db.Set<WhatsAppChannel>().SingleAsync(c => c.Id == channelId, ct);
                channel.ApplyPayment(false, services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                    AuditActorKind.System, Guid.Empty, tenantId, "WhatsApp broadcast payment missing fixture",
                    services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
        await DispatchAsync(host);
        var pausedSecond = (await DetailAsync(owner, secondId)).GetProperty("broadcast");
        Assert.Equal("Paused", pausedSecond.GetProperty("status").GetString());
        using var cancelled = await owner.PostAsJsonAsync($"/api/organization/whatsapp/broadcasts/{secondId}/cancel",
            new { version = pausedSecond.GetProperty("version").GetUInt32() }, Ct);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal("Cancelled", (await WhatsAppAttentionJourney.JsonAsync(cancelled, Ct)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Messaging_limit_401_error_marks_channel_reconnect_required_and_pauses_broadcast()
    {
        var templates = new FakeTemplates { MessagingLimitFailure = WhatsAppErrors.NumberMetaRejected("401") };
        await using var host = SignalHost(templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var broadcastId = await StageDueBroadcastAsync(host, owner, anonymous, "Promo 401", "promo_401", WhatsAppAttentionJourney.NewPhone());

        await DispatchAsync(host);

        var detail = await DetailAsync(owner, broadcastId);
        var bNode = detail.GetProperty("broadcast");
        Assert.Equal("Paused", bNode.GetProperty("status").GetString());
        Assert.Equal("ChannelReconnectRequired", bNode.GetProperty("pause").GetProperty("reason").GetString());
        var numbers = await JsonAsync(owner.GetAsync("/api/organization/whatsapp/numbers", Ct));
        Assert.Equal(1, numbers.GetProperty("reconnectRequired").GetInt32());
    }

    [Fact]
    public async Task A_broadcast_message_held_by_the_queue_goes_out_once_without_spending_attempts_when_the_module_is_back()
    {
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var ana = WhatsAppAttentionJourney.NewPhone();
        await StageDueBroadcastAsync(host, owner, anonymous, "Promo retenida", "promo_retenida", ana);
        await DispatchAsync(host);

        // Con el módulo apagado, la cola no lo manda ni le gasta un intento: espera.
        await SetModuleEnabledAsync(host, tenant, false);
        await DeliverAsync(host);
        Assert.Equal(0, meta.Count(ana, "promo_retenida"));
        var held = Assert.Single(await QueuedAsync(host), value => value.Message.To == ana && value.Message.TemplateName == "promo_retenida").Row;
        Assert.Equal((OutboxStatus.Pending, 0, (Guid?)null), (held.Status, held.Attempts, held.LeaseId));

        // Se prende antes de que su aviso lo saque: cuando le toca otra vez, sale una sola vez.
        await SetModuleEnabledAsync(host, tenant, true);
        await OutboxRows.MakeDueAsync(host.Services, held.Id, Ct);
        await DeliverAsync(host);
        await OutboxRows.MakeDueAsync(host.Services, held.Id, Ct);
        await DeliverAsync(host);
        Assert.Equal(1, meta.Count(ana, "promo_retenida"));
        await using var read = host.Services.CreateAsyncScope();
        var sent = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking().SingleAsync(value => value.Id == held.Id, Ct);
        Assert.Equal((OutboxStatus.Sent, 1), (sent.Status, sent.Attempts));
    }

    [Fact]
    public async Task A_failed_status_webhook_records_its_reason_on_the_broadcast_recipient()
    {
        await using var host = SignalHost(templates: new FakeTemplates());
        using var owner = WhatsAppAttentionJourney.Client(host);
        owner.DefaultRequestHeaders.AcceptLanguage.ParseAdd("es-AR");
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var templateId = await TemplateAsync(owner, "Promo fallida", "Marketing", "Hola, tenés {{1}} de descuento.");
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + phoneNumberId, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 1L, message_template_name = "promo_fallida", message_template_language = "es_AR", reason = "NONE" });

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, ana, "Hola", Ct);
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, beto, "Hola", Ct);
        var anaId = await ConsentAsync(owner, ana, "Accepted", []);
        var betoId = await ConsentAsync(owner, beto, "Accepted", []);

        var broadcastId = (await CreateAsync(owner, templateId, null)).GetProperty("id").GetGuid();
        await DispatchAsync(host);

        var queued = await QueuedAsync(host);
        var anaOutbox = Assert.Single(queued, item => item.Message.To == ana && item.Message.TemplateName == "promo_fallida").Row.Id;
        var betoOutbox = Assert.Single(queued, item => item.Message.To == beto && item.Message.TemplateName == "promo_fallida").Row.Id;
        var wamidAna = "wamid.bc.131049." + Guid.NewGuid().ToString("N");
        var wamidBeto = "wamid.bc.131026." + Guid.NewGuid().ToString("N");
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var observer = scope.ServiceProvider.GetServices<IOutboxDeliveryObserver>().Single(value => value.Key == "whatsapp");
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await observer.RecordAcceptedAsync(anaOutbox, OutboxDeliveryReceipt.Accepted(wamidAna, phoneNumberId, "Template"), nowUtc, ct);
                await observer.RecordAcceptedAsync(betoOutbox, OutboxDeliveryReceipt.Accepted(wamidBeto, phoneNumberId, "Template"), nowUtc, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        using (var failed = await WhatsAppAttentionJourney.WebhookAsync(anonymous, WhatsAppAttentionJourney.Statuses(phoneNumberId,
            WhatsAppAttentionJourney.Status(wamidAna, "failed", error: 131049),
            WhatsAppAttentionJourney.Status(wamidBeto, "failed", error: 131026)), Ct))
            Assert.Equal(HttpStatusCode.OK, failed.StatusCode);

        // El webhook deja cada motivo en la cola durable, en su misma transacción; lo anota el procesador dentro del alcance
        // de la organización, así una caída después del commit no lo pierde.
        Assert.Equal(new Dictionary<string, string?> { [wamidAna] = WhatsAppSendFailures.MarketingLimit, [wamidBeto] = WhatsAppSendFailures.Undeliverable },
            await WhatsAppAttentionJourney.PendingDeliveryFailuresAsync(host, [wamidAna, wamidBeto], Ct));
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
        Assert.Empty(await WhatsAppAttentionJourney.PendingDeliveryFailuresAsync(host, [wamidAna, wamidBeto], Ct));

        await using (var verify = host.Services.CreateAsyncScope())
        {
            verify.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
            var rows = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppBroadcastRecipient>()
                .AsNoTracking().Where(value => value.BroadcastId == broadcastId).ToArrayAsync(Ct);
            var anaRow = Assert.Single(rows, value => value.CustomerId == anaId);
            var betoRow = Assert.Single(rows, value => value.CustomerId == betoId);
            Assert.Equal((WhatsAppRecipientStatus.Failed, WhatsAppSendFailures.MarketingLimit), (anaRow.Status, anaRow.FailureReason));
            Assert.Equal((WhatsAppRecipientStatus.Failed, WhatsAppSendFailures.Undeliverable), (betoRow.Status, betoRow.FailureReason));
        }

        var detail = await DetailAsync(owner, broadcastId);
        Assert.Equal(2, detail.GetProperty("broadcast").GetProperty("failed").GetInt32());
        var items = detail.GetProperty("recipients").GetProperty("items").EnumerateArray().ToArray();
        var anaItem = Assert.Single(items, value => value.GetProperty("contactId").GetGuid() == anaId);
        var betoItem = Assert.Single(items, value => value.GetProperty("contactId").GetGuid() == betoId);
        Assert.Equal(("Failed", "WhatsApp frenó esta promoción por su límite de mensajes comerciales por persona. Probá más adelante."),
            (anaItem.GetProperty("status").GetString(), anaItem.GetProperty("failureReason").GetString()));
        Assert.Equal(("Failed", "WhatsApp no pudo entregarlo a ese número."),
            (betoItem.GetProperty("status").GetString(), betoItem.GetProperty("failureReason").GetString()));
    }

    [Fact]
    public async Task A_failed_status_that_arrives_before_the_acceptance_still_fails_the_chat_message_and_the_broadcast_recipient()
    {
        await using var host = SignalHost(templates: new FakeTemplates());
        using var owner = WhatsAppAttentionJourney.Client(host);
        owner.DefaultRequestHeaders.AcceptLanguage.ParseAdd("es-AR");
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var templateId = await TemplateAsync(owner, "Promo temprana", "Marketing", "Hola, tenés {{1}} de descuento.");
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + phoneNumberId, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 1L, message_template_name = "promo_temprana", message_template_language = "es_AR", reason = "NONE" });

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var ana = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, ana, "Hola", Ct);
        var anaId = await ConsentAsync(owner, ana, "Accepted", []);

        var broadcastId = (await CreateAsync(owner, templateId, null)).GetProperty("id").GetGuid();
        await DispatchAsync(host);

        var anaOutbox = Assert.Single(await QueuedAsync(host), item => item.Message.To == ana && item.Message.TemplateName == "promo_temprana").Row.Id;
        var wamidAna = "wamid.bc.early.131049." + Guid.NewGuid().ToString("N");

        // Meta avisa la falla antes de que el envío se registre como aceptado.
        using (var failed = await WhatsAppAttentionJourney.WebhookAsync(anonymous, WhatsAppAttentionJourney.Statuses(phoneNumberId,
            WhatsAppAttentionJourney.Status(wamidAna, "failed", error: 131049)), Ct))
            Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
        Assert.Empty(await WhatsAppAttentionJourney.PendingDeliveryFailuresAsync(host, [wamidAna], Ct));

        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var observer = scope.ServiceProvider.GetServices<IOutboxDeliveryObserver>().Single(value => value.Key == "whatsapp");
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await observer.RecordAcceptedAsync(anaOutbox, OutboxDeliveryReceipt.Accepted(wamidAna, phoneNumberId, "Template"), nowUtc, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        // La falla reproducida queda en la cola durable, una sola vez, y el procesador la anota dentro del alcance de la organización.
        Assert.Equal(new Dictionary<string, string?> { [wamidAna] = WhatsAppSendFailures.MarketingLimit },
            await WhatsAppAttentionJourney.PendingDeliveryFailuresAsync(host, [wamidAna], Ct));
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
        Assert.Empty(await WhatsAppAttentionJourney.PendingDeliveryFailuresAsync(host, [wamidAna], Ct));

        await using (var verify = host.Services.CreateAsyncScope())
        {
            verify.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
            var row = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppBroadcastRecipient>()
                .AsNoTracking().SingleAsync(value => value.BroadcastId == broadcastId && value.CustomerId == anaId, Ct);
            Assert.Equal((WhatsAppRecipientStatus.Failed, WhatsAppSendFailures.MarketingLimit), (row.Status, row.FailureReason));
        }
    }

    [Fact]
    public async Task Broadcast_matching_the_exact_daily_budget_finishes_in_the_same_pass_without_stalling_for_24h()
    {
        var templates = new FakeTemplates { MessagingLimit = 2 };
        await using var host = SignalHost(templates: templates);
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);

        var exactId = await StageDueBroadcastAsync(host, owner, anonymous, "Promo cupo exacto", "promo_cupo_exacto",
            WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        await DispatchAsync(host);

        var exactDetail = await DetailAsync(owner, exactId);
        Assert.Equal("Sending", Status(exactDetail));
        Assert.Equal(2, Recipients(exactDetail).Count(recipient => recipient.Item2 == "Queued"));

        // En otra organización con el mismo tope de 2 y una audiencia de 3, manda 2 y sigue «Sending».
        using var secondOwner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, secondOwner, Ct);
        var partialId = await StageDueBroadcastAsync(host, secondOwner, anonymous, "Promo tres", "promo_tres",
            WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        await DispatchAsync(host);

        var partialDetail = await DetailAsync(secondOwner, partialId);
        Assert.Equal("Sending", Status(partialDetail));
        Assert.Equal(2, Recipients(partialDetail).Count(recipient => recipient.Item2 == "Queued"));
        Assert.Equal(1, Recipients(partialDetail).Count(recipient => recipient.Item2 == "Pending"));
    }

    [Fact]
    public async Task Resume_is_offered_exactly_when_resuming_succeeds_with_two_whatsapp_accounts()
    {
        await using var host = SignalHost(templates: new FakeTemplates());
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var broadcastId = await StageDueBroadcastAsync(host, owner, anonymous, "Promo dos cuentas", "promo_dos_cuentas", WhatsAppAttentionJourney.NewPhone());
        await PauseAsync(host, tenantId, broadcastId);

        // Un segundo número, de otra cuenta de WhatsApp donde la plantilla todavía no está aprobada: el primero sigue sano, pero
        // la regla de envío pide la plantilla aprobada en todas las cuentas. «Reanudar» no se ofrece y no reanuda (KAN-88).
        var second = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, second, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        Assert.False(await CanResumeAsync(owner, broadcastId));
        await ProblemAsync(ResumeAsync(owner, broadcastId), HttpStatusCode.Conflict, WhatsAppErrors.TemplateNotApprovedCode);

        // La sincronización ya la emitió en la segunda cuenta (queda como propia, pendiente); Meta la aprueba y se ofrece y se reanuda.
        // Un estado que Meta informa sin que la aplicación lo haya emitido no aprueba nada (KAN-306).
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Set<WhatsAppTemplateState>().Add(WhatsAppTemplateState.CreateIssued("waba-" + second, "promo_dos_cuentas", "es_AR",
                WhatsAppTemplateCategory.Marketing, scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            await db.SaveChangesAsync(Ct);
        }
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + second, "message_template_status_update",
            new
            {
                @event = "APPROVED",
                message_template_id = 2L,
                message_template_name = "promo_dos_cuentas",
                message_template_language = "es_AR",
                reason = "NONE",
                message_template_category = "MARKETING",
            });
        Assert.True(await CanResumeAsync(owner, broadcastId));
        using var resumed = await ResumeAsync(owner, broadcastId);
        Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        Assert.Equal("Sending", (await WhatsAppAttentionJourney.JsonAsync(resumed, Ct)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_messaging_limit_meta_does_not_return_holds_only_that_broadcast_and_pauses_it_after_several_runs()
    {
        var logs = new CapturedLogs();
        var templates = new FlakyLimitTemplates(new FakeTemplates());
        // Con la nube simulada: si la cola manda en segundo plano la bienvenida del bot, Meta de verdad rechazaría el token y
        // pediría reconectar el número, y la difusión se pausaría por eso y no por el tope.
        await using var host = SignalHost(templates.Inner, logs).WithFakeCloud()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWhatsAppTemplateClient>();
                services.AddSingleton<IWhatsAppTemplateClient>(templates);
            }));
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        // Una vecina creada antes, con una difusión que le toca: su aviso llega primero y le pide su tope a Meta antes.
        using var neighbor = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, neighbor, Ct);
        await StageDueBroadcastAsync(host, neighbor, anonymous, "Promo vecina del tope", "promo_vecina_del_tope", WhatsAppAttentionJourney.NewPhone());
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var ana = WhatsAppAttentionJourney.NewPhone();
        var firstId = await StageDueBroadcastAsync(host, owner, anonymous, "Promo tope caido", "promo_tope_caido", ana);
        templates.PhoneNumberId = await PhoneNumberIdAsync(host, tenantId);
        var templateId = (await DetailAsync(owner, firstId)).GetProperty("broadcast").GetProperty("template").GetProperty("id").GetGuid();
        var secondId = (await CreateAsync(owner, templateId, null)).GetProperty("id").GetGuid();

        // Meta no dice el tope de la primera que pide (código 100, no es el token): esa espera y la otra sale igual (KAN-109). Cada una llega con
        // su aviso de inicio: los que dejó conectar el número miran a las dos y le volverían a preguntar.
        SignalQueue.Of(host).Lose(message => message is not TriggerWhatsAppBroadcast);
        templates.NextLimitFailures.Enqueue(WhatsAppErrors.NumberMetaRejected("100"));
        await DispatchAsync(host);
        var (first, second) = (Status(await DetailAsync(owner, firstId)), Status(await DetailAsync(owner, secondId)));
        Assert.True((first, second) is ("Scheduled", "Sending") or ("Sending", "Scheduled"), $"{first} / {second}");
        var waiting = first == "Scheduled" ? firstId : secondId;
        Assert.All(Recipients(await DetailAsync(owner, waiting)), recipient => Assert.Equal("Pending", recipient.Item2));

        // Si Meta sigue sin decirlo, la difusión se pausa al llegar a las vueltas seguidas, con el número no disponible.
        templates.Inner.MessagingLimitFailure = WhatsAppErrors.NumberMetaRejected("100");
        for (var run = 2; run < WhatsAppBroadcastBudgetResolver.FailuresBeforePause; run++)
        {
            await DispatchAsync(host, LimitRetry);
            Assert.Equal("Scheduled", Status(await DetailAsync(owner, waiting)));
        }
        await DispatchAsync(host, LimitRetry);
        var paused = (await DetailAsync(owner, waiting)).GetProperty("broadcast");
        Assert.Equal("Paused", paused.GetProperty("status").GetString());
        Assert.Equal("ChannelUnavailable", paused.GetProperty("pause").GetProperty("reason").GetString());
        Assert.Contains(logs.Records, record => record.Level == LogLevel.Warning && record.Text.Contains(waiting.ToString(), StringComparison.Ordinal)
            && record.Text.Contains("messaging limit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cancelling_a_paused_broadcast_takes_its_messages_out_of_the_queue()
    {
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        var broadcastId = await StageDueBroadcastAsync(host, owner, anonymous, "Promo cancelada en cola", "promo_cancelada_en_cola", ana, beto);
        await DispatchAsync(host);
        Assert.Equal(2, await QueuedCountAsync(host, tenantId, broadcastId));
        await PauseAsync(host, tenantId, broadcastId);

        var version = (await DetailAsync(owner, broadcastId)).GetProperty("broadcast").GetProperty("version").GetUInt32();
        using (var cancelled = await owner.PostAsJsonAsync($"/api/organization/whatsapp/broadcasts/{broadcastId}/cancel", new { version }, Ct))
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);

        Assert.Equal(0, await QueuedCountAsync(host, tenantId, broadcastId));
        var detail = await DetailAsync(owner, broadcastId);
        Assert.Equal("Cancelled", Status(detail));
        Assert.All(Recipients(detail), recipient => Assert.Equal("Pending", recipient.Item2));
        await DeliverAsync(host);
        Assert.Equal((0, 0), (meta.Count(ana, "promo_cancelada_en_cola"), meta.Count(beto, "promo_cancelada_en_cola")));
    }

    [Fact]
    public async Task Cancelling_a_paused_broadcast_with_a_long_queue_takes_out_a_bounded_part_and_the_next_run_the_rest()
    {
        await using var host = SignalHost(templates: new FakeTemplates());
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var broadcastId = await StageDueBroadcastAsync(host, owner, anonymous, "Promo cola larga", "promo_cola_larga", WhatsAppAttentionJourney.NewPhone());
        await DispatchAsync(host);
        // La cancelación saca a lo sumo sus tandas (KAN-54); el resto queda para su aviso.
        const int Left = 101;
        var atCancel = WhatsAppBroadcastService.CancelWithdrawBatches * WhatsAppBroadcastDispatchService.BatchSize;
        await CloneQueuedAsync(tenantId, broadcastId, atCancel + Left - 1);
        Assert.Equal(atCancel + Left, await QueuedCountAsync(host, tenantId, broadcastId));
        await PauseAsync(host, tenantId, broadcastId);

        var version = (await DetailAsync(owner, broadcastId)).GetProperty("broadcast").GetProperty("version").GetUInt32();
        using (var cancelled = await owner.PostAsJsonAsync($"/api/organization/whatsapp/broadcasts/{broadcastId}/cancel", new { version }, Ct))
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal(Left, await QueuedCountAsync(host, tenantId, broadcastId));

        // Con el número sano y sin pausadas, el aviso igual mira la cancelada con cola y la saca.
        await DispatchAsync(host);
        Assert.Equal(0, await QueuedCountAsync(host, tenantId, broadcastId));
        Assert.Equal("Cancelled", Status(await DetailAsync(owner, broadcastId)));
    }

    [Fact]
    public async Task A_cancelled_broadcast_whose_queue_the_runs_did_not_clear_within_a_day_is_still_taken_out_of_the_queue()
    {
        await using var host = SignalHost(templates: new FakeTemplates());
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var broadcastId = await StageDueBroadcastAsync(host, owner, anonymous, "Promo cancelada vieja", "promo_cancelada_vieja",
            WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        await DispatchAsync(host);
        Assert.Equal(2, await QueuedCountAsync(host, tenantId, broadcastId));

        // Cancelada con su cola, como la deja lo que no entró en las tandas de la cancelación, y sin que nadie atendiera su aviso
        // en el día siguiente (la app caída, por ejemplo): con el número sano, el arranque igual tiene que sacarla (KAN-387).
        await PauseAsync(host, tenantId, broadcastId, cancel: true);
        await AgeBroadcastAsync(tenantId, broadcastId, TimeSpan.FromDays(2));
        await RecoverAsync(host, tenantId);

        Assert.Equal(0, await QueuedCountAsync(host, tenantId, broadcastId));
        Assert.Equal("Cancelled", Status(await DetailAsync(owner, broadcastId)));
    }

    [Fact]
    public async Task What_a_paused_or_cancelled_broadcast_left_in_the_queue_never_reaches_meta_even_with_a_healthy_number()
    {
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        var pausedId = await StageDueBroadcastAsync(host, owner, anonymous, "Promo detenida", "promo_detenida", ana, beto);
        var templateId = (await DetailAsync(owner, pausedId)).GetProperty("broadcast").GetProperty("template").GetProperty("id").GetGuid();
        var cancelledId = (await CreateAsync(owner, templateId, null)).GetProperty("id").GetGuid();
        await DispatchAsync(host);
        Assert.Equal((2, 2), (await QueuedCountAsync(host, tenantId, pausedId), await QueuedCountAsync(host, tenantId, cancelledId)));

        // Una queda en pausa y la otra cancelada con su cola entera, como quedan hasta que llega su aviso, o lo que no entró en las
        // tandas de la cancelación. El número está sano: la cola igual no manda nada ni gasta un intento.
        await PauseAsync(host, tenantId, pausedId);
        await PauseAsync(host, tenantId, cancelledId, cancel: true);
        await DeliverAsync(host);
        Assert.Equal((0, 0), (meta.Count(ana, "promo_detenida"), meta.Count(beto, "promo_detenida")));
        var held = (await QueuedAsync(host)).Where(value => value.Message.TemplateName == "promo_detenida").Select(value => value.Row).ToArray();
        Assert.Equal(4, held.Length);
        Assert.All(held, row => Assert.Equal((OutboxStatus.Pending, 0), (row.Status, row.Attempts)));
        Assert.Contains(held, row => row.LastErrorCode == WhatsAppCloudClient.BroadcastStoppedCode);

        // Al frenarlas, la cola pidió mirar la organización: un solo aviso, y saca las dos.
        var review = Assert.Single(SignalQueue.Of(host).Pending.Select(signal => signal.Message).OfType<CheckWhatsAppBroadcasts>(),
            message => message.TenantId == tenantId);
        Assert.Equal(new CheckWhatsAppBroadcasts(tenantId, review.TurnId), review);
        await DispatchAsync(host);
        Assert.Equal((0, 0), (await QueuedCountAsync(host, tenantId, pausedId), await QueuedCountAsync(host, tenantId, cancelledId)));

        // Al reanudar la pausada, cada destinatario recibe uno; de la cancelada, nada.
        using (var resumed = await ResumeAsync(owner, pausedId))
            Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        await DispatchAsync(host);
        await DeliverAsync(host);
        Assert.Equal((1, 1), (meta.Count(ana, "promo_detenida"), meta.Count(beto, "promo_detenida")));
        Assert.Equal(("Sent", "Cancelled"), (Status(await DetailAsync(owner, pausedId)), Status(await DetailAsync(owner, cancelledId))));
    }

    [Fact]
    public async Task A_resume_that_commits_while_the_queue_cleanup_waits_for_the_lock_is_not_paused_again()
    {
        var meta = new FakeMeta();
        var hook = new QueueReadHook();
        await using var host = MetaHost(meta).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped<WhatsAppBroadcastReader>();
            services.AddScoped<IWhatsAppBroadcastReader>(provider => new HookedBroadcastReader(provider.GetRequiredService<WhatsAppBroadcastReader>(), hook));
        }));
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        var broadcastId = await StageDueBroadcastAsync(host, owner, anonymous, "Promo reanudada", "promo_reanudada", ana, beto);
        await DispatchAsync(host);
        await PauseAsync(host, tenantId, broadcastId);

        // El aviso ve la pausada con cola; antes de que tome su lock, alguien toca «Reanudar» con el número sano.
        hook.BroadcastId = broadcastId;
        hook.Next = async () =>
        {
            using var resumed = await ResumeAsync(owner, broadcastId);
            Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        };
        await ReviewAsync(host, tenantId, broadcastId);
        await DispatchAsync(host);
        Assert.Null(hook.Next);

        // Bajo el lock ya no está en pausa: no le saca la cola ni la vuelve a pausar, y cada destinatario recibe uno.
        Assert.Equal("Sending", Status(await DetailAsync(owner, broadcastId)));
        Assert.Equal(2, await QueuedCountAsync(host, tenantId, broadcastId));
        await DeliverAsync(host);
        Assert.Equal((1, 1), (meta.Count(ana, "promo_reanudada"), meta.Count(beto, "promo_reanudada")));
    }

    [Fact]
    public async Task Estimate_marks_approximate_mixed_country_rates_and_missing_rates_never_500()
    {
        // KAN-125: mayoría con tarifa propia + minoría sin tarifa marca isApproximate = true; sin ninguna tarifa devuelve
        // estimado nulo (200) y crear la difusión responde 409 controlado sin guardar nada.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var host = WhatsAppAttentionJourney.Host(isolated, new FakeGraph(), templates: new FakeTemplates());
        using var owner = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory: isolated, host: host, client: owner, ct: Ct);
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var wabaId = "waba-" + phoneNumberId;
        var promo = await TemplateAsync(owner, "Promo mixta", "Marketing", "Hola {{1}}, promo.");
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, wabaId, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 1L, message_template_name = "promo_mixta", message_template_language = "es_AR", reason = "NONE" });

        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ar1, ar2) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        var uy = "+59899001122";
        foreach (var phone in new[] { ar1, ar2 })
        {
            await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, phone, "Hola", Ct);
            await ConsentAsync(owner, phone, "Accepted", ["ar"]);
        }
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, uy, "Hola desde UY", Ct);
        await ConsentAsync(owner, uy, "Accepted", ["uy"]);

        var exact = await JsonAsync(owner.GetAsync($"/api/organization/whatsapp/broadcasts/estimate?templateId={promo}&kind=Tag&tag=ar", Ct));
        Assert.Equal((2, "AR", false), (exact.GetProperty("recipients").GetInt32(), exact.GetProperty("country").GetString(), exact.GetProperty("isApproximate").GetBoolean()));
        Assert.Equal((0.12m, "USD"), Money(exact.GetProperty("estimatedCost")));

        var mixed = await JsonAsync(owner.GetAsync($"/api/organization/whatsapp/broadcasts/estimate?templateId={promo}&kind=AllAccepting", Ct));
        Assert.Equal((3, "AR", true), (mixed.GetProperty("recipients").GetInt32(), mixed.GetProperty("country").GetString(), mixed.GetProperty("isApproximate").GetBoolean()));
        Assert.Equal((0.19m, "USD"), Money(mixed.GetProperty("estimatedCost")));

        await using (var admin = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await admin.OpenAsync(Ct);
            await using var wipe = new NpgsqlCommand("""DELETE FROM platform."WhatsAppRates";""", admin);
            await wipe.ExecuteNonQueryAsync(Ct);
        }

        var options = await JsonAsync(owner.GetAsync("/api/organization/whatsapp/broadcasts/template-options", Ct));
        var option = Assert.Single(options.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, option.GetProperty("estimatedCost").ValueKind);
        Assert.False(option.GetProperty("isApproximate").GetBoolean());

        var noRatesEstimate = await JsonAsync(owner.GetAsync($"/api/organization/whatsapp/broadcasts/estimate?templateId={promo}&kind=AllAccepting", Ct));
        Assert.Equal(3, noRatesEstimate.GetProperty("recipients").GetInt32());
        Assert.Equal(JsonValueKind.Null, noRatesEstimate.GetProperty("estimatedCost").ValueKind);
        Assert.Equal(JsonValueKind.Null, noRatesEstimate.GetProperty("country").ValueKind);
        Assert.False(noRatesEstimate.GetProperty("isApproximate").GetBoolean());

        await ProblemAsync(WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/broadcasts", new
        {
            name = "Sin tarifas",
            templateId = promo,
            variables = new[] { "20%" },
            audience = new { kind = "AllAccepting" },
        }, Ct), HttpStatusCode.Conflict, WhatsAppErrors.RatesUnavailableCode);

        var list = await JsonAsync(owner.GetAsync("/api/organization/whatsapp/broadcasts", Ct));
        Assert.Empty(list.GetProperty("broadcasts").GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Two_parallel_dispatches_respect_the_24h_messaging_limit()
    {
        var secondBroadcastId = Guid.Empty;
        var hold = new CommitHold(context => secondBroadcastId != Guid.Empty
            && context.ChangeTracker.Entries<WhatsAppBroadcastRecipient>()
                .Any(entry => entry.Entity.BroadcastId == secondBroadcastId && entry.Entity.Status == WhatsAppRecipientStatus.Queued));
        var templates = new FakeTemplates { MessagingLimit = 2 };
        await using var baseHost = SignalHost(templates: templates);
        await using var host = baseHost.WithWebHostBuilder(hold.Install);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);

        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var templateId = await TemplateAsync(owner, "Promo tope paralelo", "Marketing", "Hola, tenés {{1}} de descuento.");
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + phoneNumberId, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 1L, message_template_name = "promo_tope_paralelo", message_template_language = "es_AR", reason = "NONE" });

        var (ana, beto, caro) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        foreach (var phone in new[] { ana, beto, caro })
            await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, phone, "Hola", Ct);
        await ConsentAsync(owner, ana, "Accepted", []);

        var firstBroadcastId = (await CreateAsync(owner, templateId, null)).GetProperty("id").GetGuid();
        await DispatchAsync(host);
        Assert.Equal("Sending", Status(await DetailAsync(owner, firstBroadcastId)));

        await ConsentAsync(owner, ana, "Declined", []);
        await ConsentAsync(owner, beto, "Accepted", []);
        await ConsentAsync(owner, caro, "Accepted", []);
        secondBroadcastId = (await CreateAsync(owner, templateId, null)).GetProperty("id").GetGuid();

        async Task<WhatsAppBroadcastStep> DispatchOnceAsync()
        {
            await using var scope = host.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
            var dispatched = await scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastDispatchService>().DispatchNextAsync(Ct);
            Assert.True(dispatched.IsSuccess);
            return dispatched.Value;
        }

        var (first, second) = await hold.RaceAsync(host.Services, DispatchOnceAsync, DispatchOnceAsync, Ct);
        Assert.True(hold.SecondWaited, "La segunda copia no esperó el lock consultivo del tope de difusiones de la organización.");
        Assert.Equal([WhatsAppBroadcastStep.Skipped, WhatsAppBroadcastStep.Advanced], new[] { await first, await second }.Order());

        var secondDetail = await DetailAsync(owner, secondBroadcastId);
        Assert.Equal("Sending", Status(secondDetail));
        Assert.Equal(1, Recipients(secondDetail).Count(recipient => recipient.Item2 == "Queued"));
        Assert.Equal(1, Recipients(secondDetail).Count(recipient => recipient.Item2 == "Pending"));

        await using var verifyScope = host.Services.CreateAsyncScope();
        verifyScope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var sentCount = await verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Set<WhatsAppBroadcastRecipient>().AsNoTracking()
            .CountAsync(recipient => recipient.Status == WhatsAppRecipientStatus.Queued, Ct);
        Assert.Equal(2, sentCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_dispatch_waits_for_the_organization_lock_and_for_the_one_the_previous_version_takes_on_the_sending_number(
        bool previousVersionLock)
    {
        // KAN-675: el tope de la organización se cuenta bajo su propio lock, sin depender del lock del número. Y con dos
        // versiones a la vez (ADR 0060) la anterior cuenta el tope bajo el lock del número que envía: mientras una copia vieja
        // lo tiene, la nueva no cuenta ni envía; lo toma después del de la organización y sigue al soltarse.
        await using var host = SignalHost(templates: new FakeTemplates { MessagingLimit = 10 });
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        await StageDueBroadcastAsync(host, owner, anonymous, "Promo lock anterior", "promo_lock_anterior", WhatsAppAttentionJourney.NewPhone());

        async Task<WhatsAppBroadcastStep> DispatchOnceAsync()
        {
            await using var scope = host.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
            var dispatched = await scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastDispatchService>().DispatchNextAsync(Ct);
            Assert.True(dispatched.IsSuccess);
            return dispatched.Value;
        }

        await using var holderScope = host.Services.CreateAsyncScope();
        holderScope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var db = holderScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var channelId = await db.Set<WhatsAppChannel>().AsNoTracking()
            .Where(channel => channel.OrganizationId == tenant).Select(channel => channel.Id).SingleAsync(Ct);
        var held = previousVersionLock
            ? AdvisoryLockKeys.For(tenant, "whatsapp-broadcast", channelId)
            : AdvisoryLockKeys.For(tenant, "whatsapp-broadcast-limit", tenant);
        await using var holder = await db.Database.BeginTransactionAsync(Ct);
        await db.AcquireAdvisoryLocksAsync([held], Ct);

        var dispatch = DispatchOnceAsync();
        Assert.True(await AdvisoryWaiterAsync(held, dispatch),
            previousVersionLock
                ? "El envío no esperó el lock del número que toma la versión anterior."
                : "El envío no esperó el lock del tope de la organización.");
        await holder.CommitAsync(Ct);
        Assert.Equal(WhatsAppBroadcastStep.Advanced, await dispatch);
    }

    /// <summary>
    /// Si otra sesión de la base de esta prueba espera el lock consultivo <paramref name="key"/>, sin conceder: pg_locks lo
    /// muestra con la clave partida en classid y objid. El plazo es solo una guarda; falla antes si el envío terminó sin esperar.
    /// </summary>
    private async Task<bool> AdvisoryWaiterAsync(string key, Task dispatch)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, null, Ct);
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT 1 FROM pg_locks WHERE locktype = 'advisory' AND NOT granted
                AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                AND ((classid::bigint << 32) | objid::bigint) = hashtextextended(@key, 0))
            """, connection);
        command.Parameters.AddWithValue("key", key);
        for (var attempt = 0; attempt < 400 && !dispatch.IsCompleted; attempt++)
        {
            if ((bool)(await command.ExecuteScalarAsync(Ct))!) return true;
            await Task.Delay(25, Ct);
        }
        return false;
    }

    private static async Task<Guid> StageDueBroadcastAsync(WebApplicationFactory<Program> host, HttpClient owner, HttpClient anonymous,
        string templateName, string metaName, params string[] phones)
    {
        var phoneNumberId = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var templateId = await TemplateAsync(owner, templateName, "Marketing", "Hola, tenés {{1}} de descuento.");
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + phoneNumberId, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 1L, message_template_name = metaName, message_template_language = "es_AR", reason = "NONE" });
        foreach (var phone in phones)
        {
            await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, phoneNumberId, phone, "Hola", Ct);
            await ConsentAsync(owner, phone, "Accepted", []);
        }
        return (await CreateAsync(owner, templateId, null)).GetProperty("id").GetGuid();
    }

    /// <summary>El identificador de Meta del único número de la organización.</summary>
    private static async Task<string> PhoneNumberIdAsync(WebApplicationFactory<Program> host, Guid tenantId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>().AsNoTracking()
            .Where(channel => channel.OrganizationId == tenantId).Select(channel => channel.PhoneNumberId).SingleAsync(Ct);
    }

    /// <summary>Un host cuya Cloud API es <paramref name="meta"/>: la cola manda de verdad, sin salir de la prueba.</summary>
    private WebApplicationFactory<Program> MetaHost(FakeMeta meta, FakeTemplates? templates = null) =>
        SignalHost(templates).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddHttpClient<WhatsAppCloudClient>().ConfigurePrimaryHttpMessageHandler(() => meta)));

    /// <summary>
    /// Un host donde nadie recorre las difusiones: avanzan con los avisos que ellas y los cambios dejan, y los entrega
    /// <see cref="DispatchAsync"/>.
    /// </summary>
    private WebApplicationFactory<Program> SignalHost(FakeTemplates? templates = null, CapturedLogs? logs = null) =>
        WhatsAppAttentionJourney.Host(factory, new FakeGraph(), logs, templates: templates ?? new FakeTemplates())
            .WithWebHostBuilder(builder => SignalQueue.Install(builder, TimeSpan.FromSeconds(30), BroadcastSignals));

    private static readonly Type[] BroadcastSignals =
        [typeof(TriggerWhatsAppBroadcast), typeof(CheckWhatsAppBroadcasts), typeof(RecheckWhatsAppBroadcasts)];

    /// <summary>Corre la cola de WhatsApp como el despacho, que en las pruebas no corre solo, hasta que no queda nada que le toque.</summary>
    private static async Task DeliverAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var senders = scope.ServiceProvider.GetServices<IChannelSender>().Where(sender => sender.Key == "whatsapp").ToArray();
        var processor = scope.ServiceProvider.GetRequiredService<OutboxDeliveryProcessor>();
        for (var processed = 0; processed < 500 && await processor.ProcessOnceAsync(senders, Ct) > 0; processed++) { }
    }

    /// <summary>
    /// Pausa la difusión sin sacar su cola, como la deja el envío hasta que llega su aviso; con <paramref name="cancel"/>, además
    /// la cancela, como queda lo que no entró en las tandas de la cancelación.
    /// </summary>
    private static async Task PauseAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid broadcastId, bool cancel = false)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var broadcast = await services.GetRequiredService<IWhatsAppBroadcastRepository>().GetForUpdateAsync(broadcastId, null, ct);
            broadcast!.Pause(null, WhatsAppBroadcastPauseReason.ChannelReconnectRequired, nowUtc);
            if (cancel) Assert.True(broadcast.Cancel().IsSuccess);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, tenantId, "WhatsApp broadcast pause fixture", nowUtc));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    /// <summary>Los mensajes de la difusión que siguen en la cola, por salir.</summary>
    private static async Task<int> QueuedCountAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid broadcastId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await (from recipient in db.Set<WhatsAppBroadcastRecipient>().AsNoTracking().Where(value => value.BroadcastId == broadcastId)
                      join message in db.OutboxMessages.AsNoTracking() on recipient.OutboxMessageId equals (Guid?)message.Id
                      where (message.Status == OutboxStatus.Pending || message.Status == OutboxStatus.Failed) && message.NextAttemptAtUtc != null
                      select message.Id).CountAsync(Ct);
    }

    /// <summary>
    /// Copia en la cola el mensaje del único destinatario de la difusión, cada copia con un destinatario propio, como si la
    /// difusión hubiera encolado <paramref name="copies"/> mensajes más.
    /// </summary>
    private async Task CloneQueuedAsync(Guid tenantId, Guid broadcastId, int copies)
    {
        await using var runtime = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand("""
            WITH source_recipient AS (
                SELECT * FROM tenant."WhatsAppBroadcastRecipients" WHERE "BroadcastId" = @broadcast AND "OutboxMessageId" IS NOT NULL
            ), source_message AS (
                SELECT message.* FROM platform."OutboxMessages" message JOIN source_recipient recipient ON message."Id" = recipient."OutboxMessageId"
            ), copies AS MATERIALIZED (
                SELECT gen_random_uuid() AS "MessageId", gen_random_uuid() AS "RecipientId", gen_random_uuid() AS "CustomerId"
                FROM generate_series(1, @copies)
            ), messages AS (
                INSERT INTO platform."OutboxMessages" ("Id", "Attempts", "Channel", "CreatedAtUtc", "DiscardAfterUtc", "EncryptedPayload",
                    "LastErrorCode", "LeaseExpiresAtUtc", "LeaseId", "NextAttemptAtUtc", "OrderingKey", "Priority", "ProviderMessageId",
                    "SentAtUtc", "Status", "TenantId", "UserId")
                SELECT copies."MessageId", message."Attempts", message."Channel", message."CreatedAtUtc", message."DiscardAfterUtc",
                    message."EncryptedPayload", message."LastErrorCode", message."LeaseExpiresAtUtc", message."LeaseId", message."NextAttemptAtUtc",
                    message."OrderingKey", message."Priority", message."ProviderMessageId", message."SentAtUtc", message."Status",
                    message."TenantId", message."UserId"
                FROM copies CROSS JOIN source_message message
            )
            INSERT INTO tenant."WhatsAppBroadcastRecipients" ("TenantId", "Id", "BroadcastId", "ChangedAtUtc", "CustomerId", "FailureReason",
                "OutboxMessageId", "SentAtUtc", "Status", "WaId")
            SELECT recipient."TenantId", copies."RecipientId", recipient."BroadcastId", recipient."ChangedAtUtc", copies."CustomerId",
                recipient."FailureReason", copies."MessageId", recipient."SentAtUtc", recipient."Status", recipient."WaId"
            FROM copies CROSS JOIN source_recipient recipient;
            """, runtime);
        command.Parameters.AddWithValue("broadcast", broadcastId);
        command.Parameters.AddWithValue("copies", copies);
        Assert.Equal(copies, await command.ExecuteNonQueryAsync(Ct));
    }

    /// <summary>Corre hacia atrás el último cambio de la difusión, como si hubiera pasado <paramref name="age"/> desde entonces.</summary>
    private async Task AgeBroadcastAsync(Guid tenantId, Guid broadcastId, TimeSpan age)
    {
        await using var runtime = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand("""
            UPDATE tenant."WhatsAppBroadcasts" SET "ModifiedAtUtc" = "ModifiedAtUtc" - @age WHERE "Id" = @broadcast
            """, runtime);
        command.Parameters.AddWithValue("broadcast", broadcastId);
        command.Parameters.AddWithValue("age", age);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Ct));
    }

    private static async Task<HttpResponseMessage> ResumeAsync(HttpClient owner, Guid broadcastId)
    {
        var version = (await DetailAsync(owner, broadcastId)).GetProperty("broadcast").GetProperty("version").GetUInt32();
        return await WhatsAppAttentionJourney.PostAsync(owner, $"/api/organization/whatsapp/broadcasts/{broadcastId}/resume", new { version }, Ct);
    }

    /// <summary>«Reanudar» en el detalle y en la lista, que tienen que decir lo mismo.</summary>
    private static async Task<bool> CanResumeAsync(HttpClient owner, Guid broadcastId)
    {
        var detail = (await DetailAsync(owner, broadcastId)).GetProperty("broadcast").GetProperty("pause").GetProperty("canResume").GetBoolean();
        var listed = (await JsonAsync(owner.GetAsync("/api/organization/whatsapp/broadcasts", Ct))).GetProperty("broadcasts").GetProperty("items")
            .EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == broadcastId).GetProperty("pause").GetProperty("canResume").GetBoolean();
        Assert.Equal(detail, listed);
        return detail;
    }

    private static string? Status(JsonElement detail) => detail.GetProperty("broadcast").GetProperty("status").GetString();

    private static async Task SetModuleEnabledAsync(WebApplicationFactory<Program> host, Guid tenantId, bool enabled)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var feature = await services.GetRequiredService<ApplicationDbContext>().TenantFeatures
                .SingleAsync(value => value.TenantId == tenantId && value.FeatureKey == WhatsAppFeature.Key, ct);
            Assert.True(feature.Update(enabled, feature.Source, null).IsSuccess);
            // Avisa como Plataforma, que lo cambia desde su pantalla.
            foreach (var observer in services.GetServices<IModuleActivationObserver>())
            {
                await observer.OnModuleChangedAsync(tenantId, WhatsAppFeature.Key, ct);
                if (enabled) await observer.OnModuleActivatedAsync(tenantId, WhatsAppFeature.Key, ct);
            }
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, tenantId, "WhatsApp broadcast module fixture",
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task<Guid[]> IdsAsync(HttpClient owner, string path, string list) =>
        [.. (await JsonAsync(owner.GetAsync("/api/organization/whatsapp/" + path, Ct))).GetProperty(list).GetProperty("items").EnumerateArray()
            .Select(value => value.GetProperty("id").GetGuid())];

    private static async Task<Guid> TemplateAsync(HttpClient owner, string name, string category, string body)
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

    private static async Task<Guid> ConsentAsync(HttpClient owner, string phone, string consent, string[] tags)
    {
        var contact = Assert.Single((await JsonAsync(await owner.GetAsync($"/api/organization/whatsapp/contacts?search={Uri.EscapeDataString(phone)}", Ct)))
            .GetProperty("contacts").GetProperty("items").EnumerateArray());
        var id = contact.GetProperty("id").GetGuid();
        using var updated = await owner.PutAsJsonAsync($"/api/organization/whatsapp/contacts/{id}",
            new { name = "Cliente", tags, consent, version = contact.GetProperty("version").GetUInt32() }, Ct);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        return id;
    }

    private static async Task<JsonElement> CreateAsync(HttpClient owner, Guid templateId, DateTime? scheduledAtUtc, string? tag = null)
    {
        using var created = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/broadcasts", new
        {
            name = "Promo " + Guid.NewGuid().ToString("N")[..6],
            templateId,
            variables = new[] { "20%" },
            audience = new { kind = tag is null ? "AllAccepting" : "Tag", tag },
            scheduledAtUtc,
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return await WhatsAppAttentionJourney.JsonAsync(created, Ct);
    }

    private static Task<JsonElement> DetailAsync(HttpClient owner, Guid id) => JsonAsync(owner.GetAsync($"/api/organization/whatsapp/broadcasts/{id}", Ct));

    private static IEnumerable<(Guid, string?)> Recipients(JsonElement detail) => detail.GetProperty("recipients").GetProperty("items").EnumerateArray()
        .Select(value => (value.GetProperty("contactId").GetGuid(), value.GetProperty("status").GetString()));

    private static (decimal, string?) Money(JsonElement money) => (money.GetProperty("amount").GetDecimal(), money.GetProperty("currency").GetString());

    /// <summary>Lo que espera una difusión para volver a preguntar su tope, con un margen.</summary>
    private static readonly TimeSpan LimitRetry = WhatsAppBroadcastBudgetResolver.RetryDelay + TimeSpan.FromMinutes(1);

    /// <summary>
    /// Entrega los avisos de las difusiones que vencieron, como RabbitMQ; con <paramref name="within"/>, también los que ya estaban para ese
    /// rato. Lo que no dejó un aviso no avanza.
    /// </summary>
    private static Task DispatchAsync(WebApplicationFactory<Program> host, TimeSpan within = default) =>
        SignalQueue.Of(host).DeliverAsync(host, Ct, within);

    /// <summary>
    /// Mira todas las difusiones de la organización, aunque ya haya un aviso esperando: es el que dejaba la versión anterior, sin revisión.
    /// </summary>
    private static Task ReviewAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid broadcastId) =>
        SignalQueue.ConsumeAsync(host, new TriggerWhatsAppBroadcast(tenantId, broadcastId), Ct);

    /// <summary>
    /// Se perdió la cola y arranca una copia: retoma lo de esa organización. La base es compartida, y lo de las demás queda para su prueba.
    /// </summary>
    private static async Task RecoverAsync(WebApplicationFactory<Program> host, Guid tenantId)
    {
        var signals = SignalQueue.Of(host);
        var own = new RecheckWhatsAppBroadcasts(tenantId, Rearm: true);
        signals.Lose();
        await using (var scope = host.Services.CreateAsyncScope())
            Assert.True((await scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastTriggerService>().RequestRecoveryAsync(Ct)).IsSuccess);
        // La de una hora después queda guardada junto con la de ahora, que reparte de a cien.
        Assert.Equal(2, signals.Pending.Count);
        Assert.Equal(signals.Pending[0].DueAt + TimeSpan.FromHours(1), signals.Pending[1].DueAt, TimeSpan.FromSeconds(30));
        for (IQueuedMessage? page = signals.Pending[0].Message; page is not null;
             page = signals.Pending.Select(signal => signal.Message).FirstOrDefault(message => message is RecheckWhatsAppBroadcasts { OrganizationId: null }))
        {
            signals.Lose(message => !own.Equals(message));
            await SignalQueue.ConsumeAsync(host, page, Ct);
        }
        signals.Lose(message => !own.Equals(message));
        await signals.DeliverAsync(host, Ct);
    }

    private static async Task ButtonAsync(WebApplicationFactory<Program> host, HttpClient client, string phoneNumberId, string from, string payload)
    {
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = "waba-" + phoneNumberId, changes = new[] { new { field = "messages", value = new
            {
                messaging_product = "whatsapp",
                metadata = new { display_phone_number = "5491100000000", phone_number_id = phoneNumberId },
                messages = new[] { new
                {
                    from = from.TrimStart('+'), id = "wamid.button." + Guid.NewGuid().ToString("N"), type = "button",
                    button = new { payload, text = "No recibir más" },
                    timestamp = TimeProvider.System.GetUtcNow().ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture),
                } },
            } } } } },
        });
        using var received = await WhatsAppAttentionJourney.WebhookAsync(client, body, Ct);
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        await host.Services.GetRequiredService<IWhatsAppInboundDrain>().ProcessPendingAsync(Ct);
    }

    private static async Task<IReadOnlyList<WhatsAppOutboundMessage>> OutboxAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(value => value.Channel == "whatsapp").OrderBy(value => value.CreatedAtUtc).ThenBy(value => value.Id).ToArrayAsync(Ct);
        var messages = new List<WhatsAppOutboundMessage>();
        foreach (var row in rows)
        {
            try { messages.Add(JsonSerializer.Deserialize<WhatsAppOutboundMessage>(protector.Unprotect(row.EncryptedPayload))!); }
            catch (System.Security.Cryptography.CryptographicException) { }
        }
        return messages;
    }

    private static async Task<IReadOnlyList<(OutboxMessage Row, WhatsAppOutboundMessage Message)>> QueuedAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(value => value.Channel == "whatsapp" && value.EncryptedPayload != string.Empty).ToArrayAsync(Ct);
        var queued = new List<(OutboxMessage, WhatsAppOutboundMessage)>();
        foreach (var row in rows)
        {
            try { queued.Add((row, JsonSerializer.Deserialize<WhatsAppOutboundMessage>(protector.Unprotect(row.EncryptedPayload))!)); }
            catch (System.Security.Cryptography.CryptographicException) { }
        }
        return queued;
    }

    private static async Task ProblemAsync(Task<HttpResponseMessage> request, HttpStatusCode status, string code)
    {
        using var response = await request;
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await WhatsAppAttentionJourney.JsonAsync(response, Ct)).GetProperty("code").GetString());
    }

    private static async Task<JsonElement> JsonAsync(Task<HttpResponseMessage> request) => await JsonAsync(await request);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using (response) return await WhatsAppAttentionJourney.JsonAsync(response, Ct);
    }

    /// <summary>Las plantillas de siempre, con un tope de Meta que falla en las próximas consultas que se le encolan.</summary>
    /// <summary>
    /// Las fallas de <see cref="NextLimitFailures"/> salen solo para <see cref="PhoneNumberId"/>: también se le pide el tope a Meta para los
    /// números de otras organizaciones, que no las tienen que gastar.
    /// </summary>
    private sealed class FlakyLimitTemplates(FakeTemplates inner) : IWhatsAppTemplateClient
    {
        internal FakeTemplates Inner => inner;
        internal string? PhoneNumberId { get; set; }
        internal ConcurrentQueue<Error> NextLimitFailures { get; } = new();

        public Task<Result<WhatsAppMetaTemplate>> CreateAsync(string wabaId, string token, WhatsAppTemplateSubmission submission, CancellationToken ct) =>
            inner.CreateAsync(wabaId, token, submission, ct);

        public Task<Result> DeleteAsync(string wabaId, string token, string metaName, string metaTemplateId, CancellationToken ct) =>
            inner.DeleteAsync(wabaId, token, metaName, metaTemplateId, ct);

        public Task<Result<IReadOnlyList<WhatsAppMetaTemplate>>> ListAsync(string wabaId, string token, CancellationToken ct) =>
            inner.ListAsync(wabaId, token, ct);

        public Task<Result<int?>> GetMessagingLimitAsync(string phoneNumberId, string token, CancellationToken ct) =>
            phoneNumberId == PhoneNumberId && NextLimitFailures.TryDequeue(out var failure)
                ? Task.FromResult(Result.Failure<int?>(failure))
                : inner.GetMessagingLimitAsync(phoneNumberId, token, ct);
    }

    /// <summary>
    /// Lo que corre una vez, la próxima vez que un aviso lista la cola de las difusiones y ve <see cref="BroadcastId"/>, antes de
    /// tomar el lock. La base es compartida: el gancho espera la difusión de la prueba.
    /// </summary>
    private sealed class QueueReadHook
    {
        internal Guid BroadcastId;
        internal Func<Task>? Next;
    }

    /// <summary>El lector de siempre, que después de listar una cola con la difusión del gancho corre una vez lo que tenga.</summary>
    private sealed class HookedBroadcastReader(IWhatsAppBroadcastReader inner, QueueReadHook hook) : IWhatsAppBroadcastReader
    {
        public async Task<IReadOnlyList<WhatsAppQueuedBroadcastRow>> ListQueuedAsync(CancellationToken ct, bool onlyStopped = false)
        {
            var rows = await inner.ListQueuedAsync(ct, onlyStopped);
            if (rows.Any(row => row.BroadcastId == hook.BroadcastId) && Interlocked.Exchange(ref hook.Next, null) is { } next)
                await next();
            return rows;
        }

        public Task<PagedResult<WhatsAppBroadcastResponse>> ListAsync(WhatsAppBroadcastListRequest request,
            CancellationToken ct) => inner.ListAsync(request, ct);
        public Task<WhatsAppBroadcastListResponse> ListWithCountsAsync(WhatsAppBroadcastListRequest request,
            CancellationToken ct) => inner.ListWithCountsAsync(request, ct);
        public Task<WhatsAppBroadcastResponse?> FindAsync(Guid id, CancellationToken ct) => inner.FindAsync(id, ct);
        public Task<PagedResult<WhatsAppRecipientResponse>> ListRecipientsAsync(Guid broadcastId,
            WhatsAppBroadcastDetailRequest request, CancellationToken ct) => inner.ListRecipientsAsync(broadcastId, request, ct);
        public Task<PagedResult<WhatsAppContactBroadcastResponse>> ListForContactAsync(Guid contactId,
            WhatsAppContactBroadcastListRequest request, CancellationToken ct) => inner.ListForContactAsync(contactId, request, ct);
        public Task<Guid?> FindExpiredQueuedAsync(DateTime nowUtc, IReadOnlyCollection<Guid> skipped, CancellationToken ct) =>
            inner.FindExpiredQueuedAsync(nowUtc, skipped, ct);
        public Task<bool> IsStoppedAsync(Guid id, CancellationToken ct) => inner.IsStoppedAsync(id, ct);
        public Task<WhatsAppDueBroadcast?> FindNextDueAsync(DateTime nowUtc, IReadOnlyCollection<Guid> skipped, CancellationToken ct,
            Guid? broadcastId = null) => inner.FindNextDueAsync(nowUtc, skipped, ct, broadcastId);
        public Task<Guid?> FindNextQueuedAsync(IReadOnlyCollection<Guid> skipped, CancellationToken ct) => inner.FindNextQueuedAsync(skipped, ct);
        public Task<IReadOnlyList<WhatsAppBroadcastChannelRow>> ListSendingChannelsAsync(CancellationToken ct) => inner.ListSendingChannelsAsync(ct);
        public Task<int> CountContactsSentSinceAsync(DateTime sinceUtc, CancellationToken ct) => inner.CountContactsSentSinceAsync(sinceUtc, ct);
        public Task<DateTime?> FindPlaceReleaseAsync(DateTime sinceUtc, int excess, CancellationToken ct) =>
            inner.FindPlaceReleaseAsync(sinceUtc, excess, ct);
        public Task<IReadOnlyList<WhatsAppOpenBroadcastRow>> ListOpenAsync(CancellationToken ct) => inner.ListOpenAsync(ct);
        public Task<WhatsAppBroadcastQueueRow> FindQueueWindowAsync(Guid channelId, DateTime fromSecondUtc, CancellationToken ct) =>
            inner.FindQueueWindowAsync(channelId, fromSecondUtc, ct);
    }

    /// <summary>La Cloud API de Meta: anota desde qué número y a quién le llegó cada plantilla y la acepta, salvo otra respuesta.</summary>
    private sealed class FakeMeta : HttpMessageHandler
    {
        private readonly ConcurrentQueue<(string Number, string? To, string? Template)> _received = new();

        /// <summary>Todos los envíos que le llegaron.</summary>
        internal int Total => _received.Count;

        /// <summary>A cuántas personas distintas.</summary>
        internal int People => _received.Select(value => value.To).Distinct(StringComparer.Ordinal).Count();

        /// <summary>Lo que Meta contesta por ese teléfono en lugar de aceptarlo.</summary>
        internal ConcurrentDictionary<string, (HttpStatusCode Status, string Body)> Answers { get; } = new(StringComparer.Ordinal);

        /// <summary>Lo que Meta le contesta a cualquiera, como cuando bloquea la cuenta.</summary>
        internal (HttpStatusCode Status, string Body)? ToEveryone { get; set; }

        /// <summary>Cuántas veces le llegó esa plantilla a ese teléfono (Meta lo recibe sin el «+» y, en la Argentina, sin el 9).</summary>
        internal int Count(string phone, string template) => NumbersOf(phone, template).Length;

        /// <summary>Los números de la organización que le mandaron esa plantilla a ese teléfono, uno por envío.</summary>
        internal string[] NumbersOf(string phone, string template) =>
            [.. _received.Where(value => value.Template == template && IsFor(value.To, phone)).Select(value => value.Number)];

        private static bool IsFor(string? to, string phone) => to is not null && to.EndsWith(phone[^8..], StringComparison.Ordinal);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var root = body.RootElement;
            var recipient = root.TryGetProperty("to", out var to) ? to.GetString() : null;
            // La ruta es /<versión>/<número>/messages.
            _received.Enqueue((request.RequestUri!.Segments[^2].TrimEnd('/'), recipient,
                root.TryGetProperty("template", out var template) && template.TryGetProperty("name", out var name) ? name.GetString() : null));
            if (Answers.FirstOrDefault(answer => IsFor(recipient, answer.Key)) is { Key: not null } own)
                return new HttpResponseMessage(own.Value.Status) { Content = new StringContent(own.Value.Body) };
            if (ToEveryone is { } answer) return new HttpResponseMessage(answer.Status) { Content = new StringContent(answer.Body) };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"messages\":[{\"id\":\"wamid.fake." + Guid.NewGuid().ToString("N") + "\"}]}"),
            };
        }
    }
}
