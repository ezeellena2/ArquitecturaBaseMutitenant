using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>Frontera del diálogo guiado. No se puede confundir una orientación con un paso autorizado.</summary>
public sealed class PlatformWhatsAppServiceRequestTests
{
    private static readonly DateTime Now = DateTime.UnixEpoch.AddDays(1);
    private static readonly WhatsAppBotOption Support = new(Guid.NewGuid(), "Ayuda", WhatsAppBotAction.Support, null, null);
    private readonly PlatformWhatsAppChat _chat = PlatformWhatsAppChat.Create(Guid.NewGuid(), PhoneNumber.Create("+5491134567890").Value, Now);
    private readonly Destination _destination = new();

    [Fact]
    public async Task Text_keeps_its_kind_and_cipher_for_the_private_description()
    {
        var input = await ReceiveAsync(Context());
        Assert.True(input.CanAdvance);
        Assert.False(input.Start);
        Assert.Equal("text", input.ContentType);
        Assert.Equal("cipher", input.EncryptedText);
        Assert.DoesNotContain("cipher", input.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_the_optional_destination_a_private_choice_never_becomes_a_chat_message()
    {
        var writer = new PlatformWhatsAppServiceRequestWriter([]);
        Assert.False(writer.IsAvailable);
        Assert.True(await writer.ClaimAsync(Context("sr:" + Guid.NewGuid().ToString("N")), _chat, null, Now, TestContext.Current.CancellationToken));
        Assert.False(await writer.ClaimAsync(Context(), _chat, null, Now, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_current_choice_without_an_owner_can_only_receive_public_guidance()
    {
        var input = await ReceiveAsync(Context(BotButtons.Option(Support.Id)) with { OriginalMethodOwned = false }, Support);
        Assert.True(input.Start);
        Assert.False(input.CanAdvance);
        Assert.Null(input.UserId);
        Assert.Null(input.MethodId);
        Assert.Null(input.EncryptedText);
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("expired")]
    [InlineData("reassigned")]
    [InlineData("old-button")]
    public async Task A_suspended_or_stale_step_may_only_be_recognized_for_privacy(string reason)
    {
        _destination.IsAvailable = reason != "disabled";
        var context = Context(reason == "old-button" ? BotButtons.Option(Guid.NewGuid()) : null,
            reason == "expired" ? Now.AddDays(-1) : Now);
        if (reason == "reassigned") context = context with { OriginalMethodVerifiedAtUtc = Now.AddSeconds(1) };
        var input = await ReceiveAsync(context);
        Assert.False(input.Start);
        Assert.False(input.CanAdvance);
        Assert.Null(input.EncryptedText);
    }

    private async Task<ServiceRequestInput> ReceiveAsync(WhatsAppInboundContext context, WhatsAppBotOption? selected = null)
    {
        var writer = new PlatformWhatsAppServiceRequestWriter([_destination]);
        Assert.True(await writer.ClaimAsync(context, _chat, selected, Now, TestContext.Current.CancellationToken));
        return Assert.IsType<ServiceRequestInput>(_destination.Input);
    }

    private WhatsAppInboundContext Context(string? replyId = null, DateTime? sent = null)
    {
        var account = new UserAccountRow(Guid.NewGuid(), "Ana", "es-AR", "UTC", UserStatus.Active, false, null, null);
        var channel = new WhatsAppInboundChannel(_chat.ChannelId, null, "number", WhatsAppNumberStatus.Connected, true, "UTC");
        var message = WhatsAppMessage.Create("number", "message", "inbound", WhatsAppMessageDirection.Inbound,
            replyId is null ? WhatsAppMessageKind.Text : WhatsAppMessageKind.Interactive, WhatsAppMessageStatus.Pending, sent ?? Now, Now,
            encryptedText: "cipher", originalUserId: account.Id, originalMethodId: Guid.NewGuid(), replyId: replyId, channelId: channel.Id);
        return new(message, null, account, null, true, channel, true, Now.AddDays(-2));
    }

    private sealed class Destination : IServiceRequestIntake
    {
        public bool IsAvailable { get; set; } = true;
        public ServiceRequestInput? Input { get; private set; }

        public Task<bool> TryAcceptAsync(ServiceRequestInput input, CancellationToken ct)
        {
            Input = input;
            return Task.FromResult(true);
        }
    }
}
