using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Cuánto limpian en una pasada los trabajos de WhatsApp.</summary>
public sealed partial class CleanupCapacityTests
{
    /// <summary>Mil organizaciones que mandan cien formularios por día sin que nadie los conteste, con cien mil mensajes ya procesados al lado.</summary>
    [Fact(Explicit = true)]
    public Task Flow_offers_of_a_day_fit_in_one_run() => MeasureAsync<WhatsAppFlowSessionCleanupJob>(100_000, 20_000,
        """SELECT count(*) FROM tenant."WhatsAppFlowSessions" WHERE "ProtectedOffer" IS NOT NULL OR "ProtectedLocation" IS NOT NULL""", async world =>
        {
            var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
            var sentAtUtc = World.UtcNow.AddHours(-30);
            var customer = WhatsAppCustomer.Create(phone, sentAtUtc);
            var chat = WhatsAppChat.ForCustomer(world.ChannelId, phone, customer.Id, sentAtUtc);
            var binding = WhatsAppFlowDeprecationTests.PublishedBinding("waba-medicion", "991100", sentAtUtc);
            var session = WhatsAppFlowSession.CreateForCustomer(chat.Id, customer.Id, Guid.CreateVersion7(), binding.VersionId, 1, binding.Id,
                "Relevamiento", "es-AR", new string('a', 64), sentAtUtc, World.UtcNow.AddHours(-6), new string('o', 400), new string('b', 64));
            await world.SaveAsync(customer, chat, binding, session);
            await world.CopyAsync("tenant", "WhatsAppChats", chat.Id, 20_000, ("WaId", "'549' || (1100000000 + n)"),
                ("CustomerId", "gen_random_uuid()"));
            await world.CopyAsync("tenant", "WhatsAppFlowSessions", session.Id, 20_000, ("ConversationId", World.CopyId("WhatsAppChats")),
                ("TokenHash", "md5(n::text) || md5('token' || n)"), ("ExpiresAtUtc", "t.\"ExpiresAtUtc\" - n * interval '1 second'"));
            var message = WhatsAppMessage.Create("medicion", "wamid-medicion", WhatsAppMessage.InboundEventType, WhatsAppMessageDirection.Inbound,
                WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, sentAtUtc, sentAtUtc, channelId: world.ChannelId);
            await world.SaveAsync(message);
            await world.CopyAsync("identity", "WhatsAppMessages", message.Id, 100_000, ("Wamid", "'wamid-' || n"),
                ("ProcessedAtUtc", "now()"), ("NextAttemptAtUtc", "NULL::timestamptz"));
        });
}
