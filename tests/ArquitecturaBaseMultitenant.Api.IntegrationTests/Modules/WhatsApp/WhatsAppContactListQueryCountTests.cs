using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// La ficha de un contacto y las opciones de difusiones, números y temas sin respuesta hacen las mismas consultas con 10 que
/// con 100 filas (<c>docs/rules/rendimiento.md</c>, punto 2).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppContactListQueryCountTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute("GET /api/organization/whatsapp/contacts/{id}/conversations")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/contacts/{id}/broadcasts")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/contacts/tags")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/broadcasts/tags")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/broadcasts/template-options")]
    public async Task Contact_and_broadcast_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var baseHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = recorder.Attach(baseHost);
        using var client = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var contactId = await SeedContactAsync(tenantId);

        const string api = "/api/organization/whatsapp";
        foreach (var (route, path) in new[]
                 {
                     ("GET /api/organization/whatsapp/contacts/{id}/conversations", $"{api}/contacts/{contactId:D}/conversations"),
                     ("GET /api/organization/whatsapp/contacts/{id}/broadcasts", $"{api}/contacts/{contactId:D}/broadcasts"),
                     ("GET /api/organization/whatsapp/contacts/tags", $"{api}/contacts/tags"),
                     ("GET /api/organization/whatsapp/broadcasts/tags", $"{api}/broadcasts/tags"),
                     ("GET /api/organization/whatsapp/broadcasts/template-options", $"{api}/broadcasts/template-options"),
                 })
            await ConstantQueryCount.AssertAsync(recorder, route, size => ConstantQueryCount.GetPageAsync(client, path, size, Ct));
    }

    [Fact]
    [ConstantQueryRoute("GET /api/organization/whatsapp/numbers/company-options")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/unanswered-topics")]
    public async Task Company_options_and_unanswered_topics_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var baseHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = recorder.Attach(baseHost);
        using var client = WhatsAppAttentionJourney.Client(host);
        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        await AssistantTestData.EnableAsync(factory, tenantId);
        await WhatsAppQueryCountSeed.SaveAsync(factory, tenantId, (_, db) =>
        {
            var nowUtc = WhatsAppQueryCountSeed.NowUtc(factory);
            for (var index = 0; index < WhatsAppQueryCountSeed.Rows; index++)
            {
                var topic = new WhatsAppUnansweredTopic($"Tema {index:D3}", "Sin respuesta cargada", nowUtc.AddMinutes(-index));
                // Las dos páginas mezclan temas revisados, que suman el nombre de quien los revisó.
                if (index % 2 == 0) Assert.True(topic.Review(owner.UserId, nowUtc).IsSuccess);
                db.AddRange(topic, Company.Create($"Empresa {index:D3}", null, WhatsAppQueryCountSeed.Zone).Value);
            }
        });

        foreach (var (route, path) in new[]
                 {
                     ("GET /api/organization/whatsapp/numbers/company-options", "/api/organization/whatsapp/numbers/company-options"),
                     ("GET /api/organization/whatsapp/unanswered-topics", "/api/organization/whatsapp/unanswered-topics"),
                 })
            await ConstantQueryCount.AssertAsync(recorder, route, size => ConstantQueryCount.GetPageAsync(client, path, size, Ct));
    }

    // Un contacto con 110 conversaciones (con equipo, quien la atiende y mensajes) y 110 difusiones enviadas; otros 110
    // contactos, cada uno con su etiqueta, y 110 plantillas Marketing aprobadas.
    private async Task<Guid> SeedContactAsync(Guid tenantId)
    {
        var members = await WhatsAppQueryCountSeed.SeedAttendantsAsync(factory, tenantId);
        var channel = await WhatsAppQueryCountSeed.SeedChannelAsync(factory, tenantId);
        await WhatsAppQueryCountSeed.SeedTemplatesAsync(factory, tenantId, channel.WabaId, WhatsAppTemplateCategory.Marketing);
        var nowUtc = WhatsAppQueryCountSeed.NowUtc(factory);
        var phone = WhatsAppQueryCountSeed.NewPhone();
        var contact = WhatsAppCustomer.Create(phone, nowUtc);
        contact.Rename("Contacto con historia");
        contact.ChangeConsent(WhatsAppConsent.Accepted, WhatsAppConsentSource.Manual, nowUtc);
        await WhatsAppQueryCountSeed.SaveAsync(factory, tenantId, (_, db) =>
        {
            db.Add(contact);
            for (var index = 0; index < WhatsAppQueryCountSeed.Rows; index++)
            {
                var other = WhatsAppCustomer.Create(WhatsAppQueryCountSeed.NewPhone(), nowUtc);
                other.Rename($"Cliente {index:D3}");
                other.ReplaceTags([$"etiqueta {index:D3}"]);
                other.ChangeConsent(WhatsAppConsent.Accepted, WhatsAppConsentSource.Manual, nowUtc);

                var team = WhatsAppTeam.Create($"Equipo {index:D3}", WhatsAppInbox.Customers, null, [members[index].MemberId]);
                var chat = WhatsAppChat.ForCustomer(channel.Id, WhatsAppQueryCountSeed.NewPhone(), contact.Id, nowUtc.AddMinutes(-index));
                chat.RecordInbound(nowUtc.AddMinutes(-index), "Hola");
                chat.Transfer(team.Id, members[index].UserId, nowUtc);

                var broadcast = WhatsAppBroadcast.Create($"Difusión {index:D3}", Guid.CreateVersion7(), "promo", [],
                    WhatsAppAudienceKind.AllAccepting, null, null, 1, new Money(0m, CurrencyCode.Create("USD").Value));
                var recipient = WhatsAppBroadcastRecipient.Create(broadcast.Id, contact.Id, phone, nowUtc);
                recipient.MarkSent(Guid.CreateVersion7(), nowUtc.AddMinutes(-index));

                db.AddRange(other, team, chat, broadcast, recipient,
                    WhatsAppChatMessage.Note(chat.Id, members[index].UserId, null, "Nota", nowUtc));
            }
        });
        return contact.Id;
    }
}
