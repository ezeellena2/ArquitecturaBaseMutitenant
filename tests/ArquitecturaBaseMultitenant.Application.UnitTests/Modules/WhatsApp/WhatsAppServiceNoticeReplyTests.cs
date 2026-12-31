using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>Una cita auténtica se consume sin dar acceso al texto al bot ni al pedido.</summary>
public sealed class WhatsAppServiceNoticeReplyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Quoted_service_message_bypasses_both_bots_even_after_revocation(bool consultations, bool owned)
    {
        var scene = new Scene();
        var now = scene.Clock.GetUtcNow().UtcDateTime;
        var contact = WhatsAppContact.Create(PhoneNumber.Create(scene.Route.VerifiedPhone!).Value, now);
        var reply = scene.Reply;
        var message = WhatsAppMessage.Create("platform", "wamid.reply", WhatsAppMessage.InboundEventType,
            WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, now, now,
            contact.Id, "private", originalUserId: reply.UserId, originalMethodId: reply.PhoneMethodId,
            replyId: WhatsAppServiceNoticeReply.Mark(reply.OutboxMessageId), channelId: reply.ChannelId);
        var context = new WhatsAppInboundContext(message, contact,
            new(reply.UserId, "Ana", "es-AR", "UTC", UserStatus.Active, false, null, null), null, false,
            new(reply.ChannelId, null, "platform", WhatsAppNumberStatus.Connected, consultations, "UTC"), owned, now);
        await new WhatsAppServiceNoticeReplyIssuer(scene, OutboxValidityPolicy.Default, scene.Clock).ConsumeAsync(context, Ct);
        Assert.True(context.ServiceNoticeHandled);
        Assert.Null(message.EncryptedText);
        if (!owned)
        {
            Assert.Null(scene.Payload);
            return;
        }
        Assert.NotNull(scene.Payload);
        Assert.DoesNotContain("private", scene.Payload);
        Assert.DoesNotContain(contact.WaId, scene.Payload);
        Assert.DoesNotContain("https", scene.Payload);
        Assert.Equal(reply, JsonSerializer.Deserialize<WhatsAppServiceNoticeReply>(scene.Payload));
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("revoked-during-refresh")]
    [InlineData("channel")]
    [InlineData("method")]
    [InlineData("expired")]
    [InlineData("external")]
    [InlineData("removed")]
    [InlineData("allowed")]
    public async Task Only_the_authorized_public_link_can_leave_at_dispatch(string condition)
    {
        var scene = new Scene { Condition = condition };
        if (condition == "channel") scene.Route = scene.Route with { ChannelId = Guid.NewGuid() };
        if (condition == "expired") scene.Clock.Advance(WhatsAppChatBase.Window);
        var builder = new WhatsAppServiceNoticeReplyBuilder(condition == "removed" ? [] : [scene], scene, scene.Clock);
        var response = await builder.BuildAsync(scene.Reply, Ct);
        if (condition != "allowed")
        {
            Assert.Null(response);
            return;
        }
        Assert.NotNull(response);
        response.Validate();
        Assert.Equal("https://example.org/org/soporte/example", response.Body);
        Assert.Null(response.OrganizationId);
        Assert.Equal(scene.Reply.ChannelId, response.ChannelId);
        Assert.Empty(response.BodyParameters);
        Assert.Empty(response.TemplateName);
        Assert.Null(response.FileId);
    }

    private sealed class Scene : IOutbox, IWhatsAppServiceNoticeReader, IServiceNoticeReply
    {
        internal FakeTimeProvider Clock { get; } = new();
        internal WhatsAppServiceNoticeReply Reply { get; } = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        internal WhatsAppServiceNoticeRouteRow Route { get; set; }
        internal string? Condition { get; init; }
        internal string? Payload { get; private set; }

        internal Scene() => Route = new(Reply.UserId, "platform", "+5493515550123", Reply.PhoneMethodId,
            Clock.GetUtcNow().UtcDateTime, true, "es", new("https://example.org"), Reply.ChannelId);

        private int reads;
        public Task<WhatsAppServiceNoticeRouteRow?> ReadAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();

        public Task<WhatsAppServiceNoticeRouteRow?> ReadForReplyAsync(Guid userId, Guid methodId, CancellationToken ct)
        {
            Assert.Equal((Reply.UserId, Reply.PhoneMethodId), (userId, methodId));
            reads++;
            return Task.FromResult<WhatsAppServiceNoticeRouteRow?>(Route);
        }

        public Task<string?> ResolvePathAsync(Guid outboxMessageId, Guid userId, Guid phoneMethodId, CancellationToken ct)
        {
            Assert.Equal((Reply.OutboxMessageId, Reply.UserId, Reply.PhoneMethodId), (outboxMessageId, userId, phoneMethodId));
            if (Condition == "method") Route = Route with { VerifiedPhoneMethodId = Guid.NewGuid() };
            return Task.FromResult<string?>(Condition switch
            {
                "revoked" => null,
                "revoked-during-refresh" when reads == 2 => null,
                "external" => "//foreign.example/secret",
                _ => "/org/soporte/example"
            });
        }

        public Guid Enqueue(string channel, string payload, Guid? userId = null, OutboxEnqueueOptions? options = null)
        {
            Assert.Equal("whatsapp.notice-reply", channel);
            Assert.Equal(Reply.UserId, userId);
            Assert.NotNull(options);
            Assert.True(options.SuppressAmbientTenant);
            Assert.Equal(OutboxPriority.Reply, options.Priority);
            Assert.Null(Payload);
            Payload = payload;
            return Guid.NewGuid();
        }

        public Task<IReadOnlySet<Guid>> WithdrawAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
