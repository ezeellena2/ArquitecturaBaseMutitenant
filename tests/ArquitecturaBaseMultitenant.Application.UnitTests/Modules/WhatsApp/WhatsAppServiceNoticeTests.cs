using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>Entrega por el número de Plataforma sin conversación de Soporte ni acceso a Meta.</summary>
public sealed class WhatsAppServiceNoticeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Queue_delay_expires_the_text_window_and_only_sends_the_approved_template()
    {
        var scene = new Scene();
        scene.Wait = TimeSpan.FromHours(24);
        var receipt = await scene.SendAsync();
        Assert.True(receipt.IsAccepted);
        var message = Assert.Single(scene.Messages);
        Assert.Equal("soporte_novedad", message.TemplateName);
        Assert.Equal(["Delta"], message.BodyParameters);
        Assert.Null(message.Body);
        Assert.Null(message.ButtonParameter);
        Assert.Null(message.LinkUrl);
        Assert.Null(message.OrganizationId);
        Assert.Null(message.ChannelId);
    }

    [Theory]
    [InlineData("es", "Hay novedades en un pedido de soporte.", "Ver pedido")]
    [InlineData("en", "There is an update on a support request.", "View request")]
    public async Task In_window_without_template_only_the_public_link_and_neutral_text_leave(
        string language, string body, string label)
    {
        var scene = new Scene();
        scene.Route = scene.Route with { TemplateAvailable = false, Language = language };
        Assert.True((await scene.SendAsync()).IsAccepted);
        var message = Assert.Single(scene.Messages);
        Assert.Equal(body, message.Body);
        Assert.Equal(label, message.LinkLabel);
        Assert.Empty(message.BodyParameters);
        Assert.Equal("https://example.org/org/soporte/" + scene.Target.RequestId, message.LinkUrl);
        Assert.Equal(scene.Route.LastInboundAtUtc!.Value.AddHours(24), message.ReplyExpiresAtUtc);
        Assert.Null(message.FileId);
    }

    [Theory]
    [InlineData("phone", "ServiceNotice.Phone")]
    [InlineData("missing-method", "ServiceNotice.Phone")]
    [InlineData("empty-method", "ServiceNotice.Phone")]
    [InlineData("channel", "ServiceNotice.Unavailable")]
    [InlineData("template", "ServiceNotice.Template")]
    [InlineData("revoked", "ServiceNotice.Revoked")]
    [InlineData("other", "ServiceNotice.Revoked")]
    public async Task Fallback_keeps_the_bell_and_never_calls_transport(string change, string code)
    {
        var scene = new Scene();
        scene.Route = change switch
        {
            "phone" => scene.Route with { VerifiedPhone = null },
            "missing-method" => scene.Route with { VerifiedPhoneMethodId = null },
            "empty-method" => scene.Route with { VerifiedPhoneMethodId = Guid.Empty },
            "channel" => scene.Route with { PhoneNumberId = null },
            "template" => scene.Route with { LastInboundAtUtc = null, TemplateAvailable = false },
            "other" => scene.Route with { UserId = Guid.NewGuid() },
            _ => scene.Route
        };
        scene.Revoked = change == "revoked";
        var result = await scene.SendAsync();
        Assert.Equal(code, result.SafeCode);
        Assert.False(result.IsRetryable);
        Assert.Empty(scene.Messages);
    }

    [Fact]
    public async Task Missing_module_has_no_side_effect_and_uncertain_receipt_is_not_a_retry()
    {
        var scene = new Scene();
        var off = new UnavailableServiceNoticeSender();
        Assert.Equal("ServiceNotice.Unavailable", (await off.SendAsync(scene.Target, scene, scene, Ct)).SafeCode);
        Assert.Empty(scene.Messages);
        scene.Uncertain = true;
        Assert.True((await scene.SendAsync()).IsUncertain);
        Assert.Single(scene.Messages);
    }

    [Fact]
    public async Task Permission_revoked_while_the_number_is_being_checked_stops_the_delivery()
    {
        var scene = new Scene { RevokeOnRefresh = true };
        Assert.Equal("ServiceNotice.Revoked", (await scene.SendAsync()).SafeCode);
        Assert.Empty(scene.Messages);
    }

    [Theory]
    [InlineData("withdraw", false)]
    [InlineData("withdraw", true)]
    [InlineData("reassign", false)]
    [InlineData("reassign", true)]
    [InlineData("replace", false)]
    [InlineData("replace", true)]
    public async Task A_number_changed_during_final_authorization_never_receives_the_notice(string change, bool expired)
    {
        var scene = new Scene { ChangeDuringAuthorization = change };
        if (expired) scene.Wait = TimeSpan.FromHours(24);
        var result = await scene.SendAsync();
        Assert.True(scene.Changed);
        Assert.Empty(scene.Messages);
        Assert.Equal("ServiceNotice.Revoked", result.SafeCode);
        Assert.False(result.IsAccepted);
        Assert.False(result.IsRetryable);
    }

    private sealed class Scene : IWhatsAppServiceNoticeReader, IServiceNoticePreference, IChannelReceiptSender
    {
        private readonly FakeTimeProvider clock = new();
        internal ServiceNoticeTarget Target { get; } = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        internal WhatsAppServiceNoticeRouteRow Route { get; set; }
        internal bool RevokeOnRefresh { get; init; }
        internal string? ChangeDuringAuthorization { get; init; }
        internal bool Changed { get; private set; }
        private int authorizations;
        private int reads;
        private readonly Guid factId = Guid.NewGuid();
        internal bool Revoked { get; set; }
        internal bool Uncertain { get; set; }
        internal TimeSpan Wait { get; set; }
        internal List<WhatsAppOutboundMessage> Messages { get; } = [];
        public string Key => "whatsapp";

        internal Scene() => Route = new(Target.UserId, "platform", "+5493515550123", Guid.NewGuid(), clock.GetUtcNow().UtcDateTime,
            true, "es", new Uri("https://example.org"));

        internal Task<OutboxDeliveryReceipt> SendAsync() =>
            new WhatsAppServiceNoticeSender(this, clock).SendAsync(Target, this, this, Ct);

        public Task<WhatsAppServiceNoticeRouteRow?> ReadAsync(Guid userId, CancellationToken ct)
        {
            if (++reads == 2 && RevokeOnRefresh) Revoked = true;
            return Task.FromResult<WhatsAppServiceNoticeRouteRow?>(Route);
        }

        public Task<ServiceNotice?> AuthorizeAsync(ServiceNoticeTarget target, Guid phoneMethodId, CancellationToken ct)
        {
            Assert.Equal(Route.VerifiedPhoneMethodId, phoneMethodId);
            clock.Advance(Wait);
            Wait = TimeSpan.Zero;
            if (++authorizations == 2 && ChangeDuringAuthorization is not null)
            {
                Route = ChangeDuringAuthorization switch
                {
                    "withdraw" => Route with { VerifiedPhone = null, VerifiedPhoneMethodId = null },
                    "reassign" => Route with { UserId = Guid.NewGuid() },
                    "replace" => Route with { VerifiedPhone = "+5493515550145", VerifiedPhoneMethodId = Guid.NewGuid() },
                    _ => throw new InvalidOperationException()
                };
                Changed = true;
            }
            var recipient = Route.VerifiedPhoneMethodId is { } id ? new ServiceNoticeRecipient(Route.UserId, id) : null;
            return Task.FromResult<ServiceNotice?>(Revoked ? null :
                new(Target, "Delta", "/org/soporte/" + Target.RequestId, [factId], recipient));
        }

        public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, Guid messageId, CancellationToken ct)
        {
            Assert.Null(organizationId);
            Assert.Equal(Target.MessageId, messageId);
            var message = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload)!;
            message.Validate();
            Messages.Add(message);
            return Task.FromResult(Uncertain ? OutboxDeliveryReceipt.Uncertain("Unknown") : OutboxDeliveryReceipt.Accepted());
        }

        public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, CancellationToken ct) => throw new NotSupportedException();
        public Task SendAsync(string payload, CancellationToken ct) => throw new NotSupportedException();
    }
}
