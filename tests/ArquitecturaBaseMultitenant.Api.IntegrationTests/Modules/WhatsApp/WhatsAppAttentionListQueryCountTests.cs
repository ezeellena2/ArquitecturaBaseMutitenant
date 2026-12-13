using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Lo que arma la atención de la organización (equipos, opciones de «Pasar a» y plantillas de una conversación) hace las mismas
/// consultas con 10 que con 100 filas (<c>docs/rules/rendimiento.md</c>, punto 2).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppAttentionListQueryCountTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute("GET /api/organization/whatsapp/teams")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/teams/member-options")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/customers/inbox-teams")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/internal/inbox-teams")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/customers/conversations/{id}/transfer-options/teams")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/internal/conversations/{id}/transfer-options/teams")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/customers/conversations/{id}/transfer-options/people")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/internal/conversations/{id}/transfer-options/people")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/customers/conversations/{id}/template-options")]
    [ConstantQueryRoute("GET /api/organization/whatsapp/internal/conversations/{id}/template-options")]
    public async Task Organization_attention_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var baseHost = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        await using var host = recorder.Attach(baseHost);
        using var client = WhatsAppAttentionJourney.Client(host);
        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var (customerChatId, internalChatId) = await SeedAsync(tenantId, owner.UserId);

        const string api = "/api/organization/whatsapp";
        var customer = $"{api}/customers/conversations/{customerChatId:D}";
        var staff = $"{api}/internal/conversations/{internalChatId:D}";
        foreach (var (route, path) in new[]
                 {
                     ("GET /api/organization/whatsapp/teams", $"{api}/teams"),
                     ("GET /api/organization/whatsapp/teams/member-options", $"{api}/teams/member-options"),
                     ("GET /api/organization/whatsapp/customers/inbox-teams", $"{api}/customers/inbox-teams"),
                     ("GET /api/organization/whatsapp/internal/inbox-teams", $"{api}/internal/inbox-teams"),
                     ("GET /api/organization/whatsapp/customers/conversations/{id}/transfer-options/teams", $"{customer}/transfer-options/teams"),
                     ("GET /api/organization/whatsapp/internal/conversations/{id}/transfer-options/teams", $"{staff}/transfer-options/teams"),
                     ("GET /api/organization/whatsapp/customers/conversations/{id}/transfer-options/people", $"{customer}/transfer-options/people"),
                     ("GET /api/organization/whatsapp/internal/conversations/{id}/transfer-options/people", $"{staff}/transfer-options/people"),
                     ("GET /api/organization/whatsapp/customers/conversations/{id}/template-options", $"{customer}/template-options"),
                     ("GET /api/organization/whatsapp/internal/conversations/{id}/template-options", $"{staff}/template-options"),
                 })
            await ConstantQueryCount.AssertAsync(recorder, route, size => ConstantQueryCount.GetPageAsync(client, path, size, Ct));
    }

    // Por bandeja, 110 equipos con un integrante distinto cada uno, y un chat sin equipo: las personas salen de todos.
    private async Task<(Guid CustomerChatId, Guid InternalChatId)> SeedAsync(Guid tenantId, Guid ownerId)
    {
        var members = await WhatsAppQueryCountSeed.SeedAttendantsAsync(factory, tenantId);
        var channel = await WhatsAppQueryCountSeed.SeedChannelAsync(factory, tenantId);
        await WhatsAppQueryCountSeed.SeedTemplatesAsync(factory, tenantId, channel.WabaId, WhatsAppTemplateCategory.Utility);
        var nowUtc = WhatsAppQueryCountSeed.NowUtc(factory);
        var phone = WhatsAppQueryCountSeed.NewPhone();
        var contact = WhatsAppCustomer.Create(phone, nowUtc);
        contact.Rename("Contacto");
        var customerChat = WhatsAppChat.ForCustomer(channel.Id, phone, contact.Id, nowUtc);
        customerChat.RecordInbound(nowUtc, "Hola");
        var internalChat = WhatsAppChat.ForMember(channel.Id, WhatsAppQueryCountSeed.NewPhone(), ownerId, nowUtc);
        internalChat.RecordInbound(nowUtc, "Hola");
        await WhatsAppQueryCountSeed.SaveAsync(factory, tenantId, (_, db) =>
        {
            for (var index = 0; index < WhatsAppQueryCountSeed.Rows; index++)
            {
                db.AddRange(
                    WhatsAppTeam.Create($"Clientes {index:D3}", WhatsAppInbox.Customers, null, [members[index].MemberId]),
                    WhatsAppTeam.Create($"Internos {index:D3}", WhatsAppInbox.Internal, null, [members[index].MemberId]));
            }

            db.AddRange(contact, customerChat, internalChat);
        });
        return (customerChat.Id, internalChat.Id);
    }
}
