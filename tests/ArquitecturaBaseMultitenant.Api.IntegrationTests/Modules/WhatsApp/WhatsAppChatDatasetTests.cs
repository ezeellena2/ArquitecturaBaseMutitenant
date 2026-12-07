using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy.ReportDatasetJourney;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// ADR 0074, pilar 2: <c>whatsapp_chats@1</c> es del módulo WhatsApp, pide las dos bandejas y cuenta los chats de la
/// organización, con los responsables como sujetos.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppChatDatasetTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public Task The_dataset_belongs_to_the_module_and_asks_for_both_inboxes() =>
        AssertDeclaredAsync(factory, "whatsapp_chats@1", [Permissions.WhatsApp.Customers, Permissions.WhatsApp.Internal],
            WhatsAppFeature.Key);

    [Fact]
    public async Task Chats_count_by_inbox_and_assignee()
    {
        var (owner, own, other) = await TwoOrganizationsAsync(factory, "Chats");
        var ownChannel = await ChannelAsync(own);
        var otherChannel = await ChannelAsync(other);
        await SeedAsync(factory, own, context =>
        {
            var customer = WhatsAppCustomer.Create(Phone(), NowUtc);
            var customerChat = WhatsAppChat.ForCustomer(ownChannel, Phone(), customer.Id, NowUtc);
            Assert.True(customerChat.Take(owner, NowUtc).IsSuccess);
            var untaken = WhatsAppChat.ForCustomer(ownChannel, Phone(), customer.Id, NowUtc);
            var internalChat = WhatsAppChat.ForMember(ownChannel, Phone(), owner, NowUtc);
            Assert.True(internalChat.Take(owner, NowUtc).IsSuccess);
            context.Add(customer);
            context.AddRange(customerChat, untaken, internalChat);
        });
        await SeedAsync(factory, other, context => context.Add(WhatsAppChat.ForMember(otherChannel, Phone(), owner, NowUtc)));

        var byInbox = await RunAsync(factory, own, Query("whatsapp_chats", [], ["inbox"]));
        Assert.Equal([("Customers", 2m), ("Internal", 1m)], Pairs(byInbox));

        var byAssignee = await RunAsync(factory, own, Query("whatsapp_chats", [], ["assignee"]));
        Assert.Equal([owner], byAssignee.SubjectUserIds);
        Assert.Single(byAssignee.Rows, row => row[0] is Guid id && id == owner && (decimal)row[1]! == 2m);

        // Para una persona, quien atiende se ve por su nombre y nunca por su id; el dueño de la fixture no tiene nombre,
        // así que se ve por su correo a medias y no como una fila vacía.
        var named = await RunAsync(factory, own, Query("whatsapp_chats", [], ["assignee"]), named: true);
        Assert.Single(named.Rows, row => row[0] is string label && label.Contains("***@", StringComparison.Ordinal) && (decimal)row[1]! == 2m);
    }

    private async Task<Guid> ChannelAsync(Guid tenantId)
    {
        var numberId = WhatsAppAttentionJourney.NewNumberId();
        var channel = WhatsAppChannel.Connect(tenantId, null, numberId, "waba-" + numberId, Phone(), "Reportes", false, true,
            WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", NowUtc);
        await WhatsAppPrivacyFixture.TransactionAsync(factory.Services, (services, _) =>
        {
            services.GetRequiredService<ISecurityEventRepository>().Add(
                SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantId, "Test channel", NowUtc));
            services.GetRequiredService<ApplicationDbContext>().Add(channel);
            return Task.CompletedTask;
        }, Ct);
        return channel.Id;
    }

    private static PhoneNumber Phone() => PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
}
