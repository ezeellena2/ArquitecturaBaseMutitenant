using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// «Mensajes» del perfil personal hace las mismas consultas con 10 que con 100 filas (<c>docs/rules/rendimiento.md</c>,
/// punto 2). Con base propia: crea más de cien organizaciones.
/// </summary>
public sealed class PersonalWhatsAppListQueryCountTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute("GET /api/me/whatsapp/conversations")]
    public async Task Linked_conversations_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var baseHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = recorder.Attach(baseHost);
        using var client = WhatsAppAttentionJourney.Client(host);
        var (person, organizationId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        await AccountJourney.AuthorizeAsync(client, "consumer", Ct);
        var consumerId = await AssistantTestData.ActiveTenantAsync(client);
        var channel = await WhatsAppQueryCountSeed.SeedChannelAsync(factory, organizationId);
        var nowUtc = WhatsAppQueryCountSeed.NowUtc(factory);
        var chats = new List<WhatsAppChat>(WhatsAppQueryCountSeed.Rows);
        await WhatsAppQueryCountSeed.SaveAsync(factory, organizationId, (_, db) =>
        {
            var contact = WhatsAppCustomer.Create(WhatsAppQueryCountSeed.NewPhone(), nowUtc);
            db.Add(contact);
            for (var index = 0; index < WhatsAppQueryCountSeed.Rows; index++)
            {
                var chat = WhatsAppChat.ForCustomer(channel.Id, WhatsAppQueryCountSeed.NewPhone(), contact.Id, nowUtc);
                db.Add(chat);
                chats.Add(chat);
            }
        });
        await WhatsAppQueryCountSeed.SaveSharedAsync(factory, organizationId, (_, db) =>
        {
            foreach (var (chat, index) in chats.Select((chat, index) => (chat, index)))
            {
                var link = WhatsAppConversationLink.Create(consumerId, chat.Id, person.UserId, "Persona",
                    $"Organización {index:D3}", channel.DisplayNumber!, nowUtc);
                link.RecordMessage(nowUtc.AddMinutes(-index), "Hola");
                db.Add(link);
            }
        });

        await ConstantQueryCount.AssertAsync(recorder, "GET /api/me/whatsapp/conversations",
            size => ConstantQueryCount.GetPageAsync(client, "/api/me/whatsapp/conversations", size, Ct));
    }

    [Fact]
    [ConstantQueryRoute("GET /api/me/whatsapp/chats")]
    public async Task Account_chats_make_the_same_queries_for_ten_or_one_hundred_organizations()
    {
        var recorder = new RequestSqlRecorder();
        await using var baseHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = recorder.Attach(baseHost);
        using var client = WhatsAppAttentionJourney.Client(host);
        var person = await AccountJourney.RegisterAsync(host, client, Ct);
        await AccountJourney.AuthorizeAsync(client, "consumer", Ct);
        var consumerId = await AssistantTestData.ActiveTenantAsync(client);
        var prefix = Guid.NewGuid().ToString("N")[..8];
        for (var index = 0; index < WhatsAppQueryCountSeed.Rows; index++)
            await SeedOrganizationAsync(person, consumerId, $"Chat {index:D3} {prefix}", linked: index % 2 == 0);

        await ConstantQueryCount.AssertAsync(recorder, "GET /api/me/whatsapp/chats",
            size => ConstantQueryCount.GetPageAsync(client, "/api/me/whatsapp/chats", size, Ct));
    }

    // Las dos páginas mezclan organizaciones con chat vinculado y organizaciones que solo tienen su número conectado.
    private async Task SeedOrganizationAsync(AccountJourney person, Guid consumerId, string name, bool linked)
    {
        var organizationId = await OrganizationJourney.StageAsync(factory, person, name, Ct);
        await WhatsAppAttentionJourney.EnableAsync(factory, organizationId, Ct);
        var nowUtc = WhatsAppQueryCountSeed.NowUtc(factory);
        var channel = WhatsAppQueryCountSeed.NewChannel(organizationId, nowUtc);
        await WhatsAppQueryCountSeed.SaveAsync(factory, null, (services, db) =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, organizationId, "Prueba de consultas", nowUtc));
            db.Add(channel);
        });
        if (!linked) return;

        var chat = WhatsAppChat.ForMember(channel.Id, WhatsAppQueryCountSeed.NewPhone(), person.UserId, nowUtc);
        await WhatsAppQueryCountSeed.SaveAsync(factory, organizationId, (_, db) => db.Add(chat));
        await WhatsAppQueryCountSeed.SaveSharedAsync(factory, organizationId, (_, db) => db.Add(
            WhatsAppConversationLink.Create(consumerId, chat.Id, person.UserId, "Persona", name, channel.DisplayNumber!, nowUtc)));
    }
}
