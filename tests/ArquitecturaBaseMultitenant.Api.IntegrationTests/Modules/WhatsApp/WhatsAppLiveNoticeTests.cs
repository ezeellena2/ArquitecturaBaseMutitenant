using System.Collections.Concurrent;
using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Notifications;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppLiveNoticeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_inbound_message_refreshes_the_authorized_chat_on_another_replica()
    {
        await using var writer = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        await using var replica = factory.WithWebHostBuilder(_ => { });
        using var owner = WhatsAppAttentionJourney.Client(writer);
        using var webhook = WhatsAppAttentionJourney.Client(writer);
        using var viewer = WhatsAppAttentionJourney.Client(replica);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, writer, owner, Ct);
        viewer.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;
        var companyId = await OrganizationJourney.CreateCompanyAsync(owner, "Atención en dos réplicas", Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct, companyId: companyId);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        const string conversations = "/api/organization/whatsapp/customers/conversations";
        using var before = await viewer.GetAsync(conversations, Ct);
        var initialList = await WhatsAppAttentionJourney.JsonAsync(before, Ct);
        Assert.Empty(initialList.GetProperty("conversations").GetProperty("items").EnumerateArray());
        using var stream = await LiveNoticesMultiCopyTests.OpenAsync(viewer);
        using var events = await LiveNoticesMultiCopyTests.ReaderAsync(stream);

        await WhatsAppAttentionJourney.ReceiveAsync(writer, webhook, number, WhatsAppAttentionJourney.NewPhone(), "Consulta real por HTTP", Ct);

        Assert.Equal("event: notice", await LiveNoticesMultiCopyTests.LineAsync(events));
        using var notice = await LiveNoticesMultiCopyTests.DataAsync(events);
        Assert.Equal("whatsapp", notice.RootElement.GetProperty("topic").GetString());
        Assert.Equal(companyId, notice.RootElement.GetProperty("companyId").GetGuid());
        using var after = await viewer.GetAsync(conversations, Ct);
        var refreshedList = await WhatsAppAttentionJourney.JsonAsync(after, Ct);
        var chat = Assert.Single(refreshedList.GetProperty("conversations").GetProperty("items").EnumerateArray());
        Assert.Equal(chat.GetProperty("id").GetGuid(), notice.RootElement.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Inbound_take_send_and_outbox_settlement_use_the_number_company()
    {
        var notices = new WhatsAppNoticeCapture();
        await using var host = notices.Attach(WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud());
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var companyId = await OrganizationJourney.CreateCompanyAsync(owner, "Atención en vivo", Ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct, companyId: companyId);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        notices.Items.Clear();

        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, number, phone, "Necesito atención", Ct);
        const string conversations = "/api/organization/whatsapp/customers/conversations";
        using var response = await owner.GetAsync(conversations, Ct);
        var list = await WhatsAppAttentionJourney.JsonAsync(response, Ct);
        var chatId = Assert.Single(list.GetProperty("conversations").GetProperty("items").EnumerateArray())
            .GetProperty("id").GetGuid();
        var expected = (LiveNoticeAddress.Tenant(tenantId), new LiveNotice(LiveNoticeKind.WhatsAppCustomers, chatId, companyId));
        Assert.Equal(expected, Assert.Single(notices.Items));

        using var taken = await owner.PostAsync($"{conversations}/{chatId}/take", null, Ct);
        Assert.Equal(HttpStatusCode.OK, taken.StatusCode);
        Assert.Equal([expected, expected], notices.Items.ToArray());

        using var sent = await WhatsAppAttentionJourney.PostAsync(owner, $"{conversations}/{chatId}/messages",
            new { text = "Hola, te atiendo" }, Ct);
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        Assert.Equal([expected, expected, expected], notices.Items.ToArray());

        await using var scope = host.Services.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxDrain>();
        var whatsapp = Assert.Single(scope.ServiceProvider.GetServices<IChannelSender>(),
            sender => string.Equals(sender.Key, "whatsapp", StringComparison.Ordinal));
        var countBefore = notices.Items.Count;
        for (var attempt = 0; attempt < 4 && notices.Items.Count == countBefore; attempt++)
            await outbox.ProcessOnceAsync([whatsapp], Ct);

        Assert.True(notices.Items.Count > countBefore);
        Assert.All(notices.Items, item => Assert.Equal(expected, item));
    }
}

internal sealed class WhatsAppNoticeCapture
{
    internal ConcurrentQueue<(LiveNoticeAddress Address, LiveNotice Notice)> Items { get; } = new();

    internal WebApplicationFactory<Program> Attach(WebApplicationFactory<Program> host) =>
        host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<ILiveNoticeOutbox>(scope => new TransactionalNotices(scope.GetRequiredService<IAfterCommit>(), Items))));

    private sealed class TransactionalNotices(IAfterCommit afterCommit,
        ConcurrentQueue<(LiveNoticeAddress Address, LiveNotice Notice)> items) : ILiveNoticeOutbox
    {
        public void Add(LiveNoticeAddress address, LiveNotice notice) =>
            afterCommit.Add(() => items.Enqueue((address, notice)));
    }
}
