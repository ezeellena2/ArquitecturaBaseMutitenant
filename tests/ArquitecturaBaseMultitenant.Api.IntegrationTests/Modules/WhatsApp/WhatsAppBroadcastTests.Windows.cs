using System.Net;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed partial class WhatsAppBroadcastTests
{
    [Fact]
    public async Task Broadcast_window_is_capped_and_expired_pending_audience_can_only_be_rescheduled_once()
    {
        const string root = "/api/organization/whatsapp/broadcasts";
        var clock = new BroadcastWindowClock();
        await using var original = MetaHost(new FakeMeta());
        await using var host = original.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock))));
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        (await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct)).Dispose();
        var templateId = await TemplateAsync(owner, "Promo ventana", "Marketing", "Hola, tenés {{1}} de descuento.");
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + number, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 1L, message_template_name = "promo_ventana", message_template_language = "es_AR", reason = "NONE" });
        var originalPhone = await AddContactAsync();

        var start = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds() + 60).UtcDateTime;
        var estimate = await JsonAsync(owner.GetAsync($"{root}/estimate?templateId={templateId}&kind=AllAccepting", Ct));
        var hours = estimate.GetProperty("maxValidityHours").GetInt32();
        Assert.True(hours > 0);
        await ProblemAsync(CreateWindowAsync(start), HttpStatusCode.BadRequest, "WhatsApp.Broadcast.InvalidWindow");
        await ProblemAsync(CreateWindowAsync(start.AddHours(hours).AddSeconds(1)), HttpStatusCode.BadRequest, "WhatsApp.Broadcast.InvalidWindow");
        var end = start.AddMinutes(1);
        var created = await JsonAsync(CreateWindowAsync(end));
        Assert.Equal(end, created.GetProperty("effectiveSendUntilUtc").GetDateTime());
        Assert.Equal(hours, created.GetProperty("maxValidityHours").GetInt32());
        Assert.Equal(1, created.GetProperty("pending").GetInt32());
        Assert.Equal(0, created.GetProperty("queued").GetInt32());
        var id = created.GetProperty("id").GetGuid();

        await AddContactAsync();
        clock.Offset = TimeSpan.FromMinutes(2);
        // La señal de cierre aún no se procesó. El filtro, el resumen y el detalle ya deben coincidir.
        var list = await JsonAsync(owner.GetAsync($"{root}?status=Paused", Ct));
        Assert.Equal(1, list.GetProperty("paused").GetInt32());
        Assert.Equal(0, list.GetProperty("scheduled").GetInt32());
        Assert.Equal(id, Assert.Single(list.GetProperty("broadcasts").GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        await DispatchAsync(host);
        var expired = (await DetailAsync(owner, id)).GetProperty("broadcast");
        Assert.Equal("WindowExpired", expired.GetProperty("pause").GetProperty("reason").GetString());
        Assert.False(expired.GetProperty("pause").GetProperty("canResume").GetBoolean());
        Assert.True(expired.GetProperty("canReschedule").GetBoolean());
        await ProblemAsync(ResumeAsync(owner, id), HttpStatusCode.Conflict, "WhatsApp.Broadcast.WindowExpired");
        var request = new { version = expired.GetProperty("version").GetUInt32(), scheduledAtUtc = start.AddMinutes(2) };
        await ConsentAsync(owner, originalPhone, "Declined", []);
        Assert.False((await DetailAsync(owner, id)).GetProperty("broadcast").GetProperty("canReschedule").GetBoolean());
        await ProblemAsync(WhatsAppAttentionJourney.PostAsync(owner, $"{root}/{id}/reschedule", request, Ct), HttpStatusCode.Conflict,
            "WhatsApp.Broadcast.NoEligibleRecipients");
        await ConsentAsync(owner, originalPhone, "Accepted", []);
        var key = Guid.NewGuid().ToString();
        var rescheduled = await JsonAsync(WhatsAppAttentionJourney.PostAsync(owner, $"{root}/{id}/reschedule", request, Ct, key));
        var replay = await JsonAsync(WhatsAppAttentionJourney.PostAsync(owner, $"{root}/{id}/reschedule", request, Ct, key));
        Assert.Equal(rescheduled.GetProperty("version").GetUInt32(), replay.GetProperty("version").GetUInt32());
        Assert.Equal("Scheduled", rescheduled.GetProperty("status").GetString());
        Assert.Equal(1, rescheduled.GetProperty("recipients").GetInt32());
        Assert.Equal(created.GetProperty("scheduleRevision").GetInt32() + 1, rescheduled.GetProperty("scheduleRevision").GetInt32());
        Assert.Equal(request.scheduledAtUtc.AddHours(hours), rescheduled.GetProperty("effectiveSendUntilUtc").GetDateTime());
        using var stale = await WhatsAppAttentionJourney.PostAsync(owner, $"{root}/{id}/reschedule", request, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        // Si se retrasaron ambos avisos de la revisión anterior, ninguno puede ejecutar la nueva, ya vencido su inicio.
        clock.Offset = TimeSpan.FromMinutes(4);
        var old = new TriggerWhatsAppBroadcast(tenantId, id, created.GetProperty("scheduleRevision").GetInt32());
        foreach (var signal in new[] { old, old with { Closing = true } })
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var access = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var trigger = scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastTriggerService>();
            Assert.True((await trigger.ConsumeAsync(signal, Ct)).IsSuccess);
        }
        Assert.Equal("Scheduled", Status(await DetailAsync(owner, id)));
        Assert.Equal(0, await QueuedCountAsync(host, tenantId, id));
        await DispatchAsync(host);
        Assert.Equal(1, await QueuedCountAsync(host, tenantId, id));

        Task<HttpResponseMessage> CreateWindowAsync(DateTime sendUntilUtc) => WhatsAppAttentionJourney.PostAsync(owner, root,
            new { name = "Ventana", templateId, variables = new[] { "20%" }, audience = new { kind = "AllAccepting" }, scheduledAtUtc = start, sendUntilUtc }, Ct);

        async Task<string> AddContactAsync()
        {
            var phone = WhatsAppAttentionJourney.NewPhone();
            await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, phone, "Hola", Ct);
            await ConsentAsync(owner, phone, "Accepted", []);
            return phone;
        }
    }

    private sealed class BroadcastWindowClock : TimeProvider
    {
        public TimeSpan Offset { get; set; }
        public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + Offset;
    }
}
