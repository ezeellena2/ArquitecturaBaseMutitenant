using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>Salida S7 aislada. Los cambios ocurren entre la primera lectura y la entrega, sin red.</summary>
public sealed class WhatsAppServiceRequestSenderTests : IWhatsAppServiceRequestReader, IServiceRequestReplySource, IChannelReceiptSender
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider _clock = new();
    private readonly ServiceRequestReplyKey _key = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly Guid _id = Guid.NewGuid();
    private readonly List<WhatsAppOutboundMessage> _sent = [];
    private readonly WhatsAppServiceRequestRouteRow _original;
    private readonly string _choice = "sr:" + Guid.NewGuid().ToString("N");
    private WhatsAppServiceRequestRouteRow? _current;
    private string? _change;
    private int _prepared;

    public WhatsAppServiceRequestSenderTests()
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        _current = _original = new(_key, _id, new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), now.AddDays(-1)),
            "1234567", "+5493515550145", "es", now, now.AddMinutes(10), Guid.NewGuid(), now.AddMinutes(1));
    }

    [Fact]
    public async Task A_single_preparation_uses_the_reserved_id_and_preserves_an_uncertain_receipt()
    {
        var result = await SendReplyAsync();
        Assert.True(result.IsUncertain);
        Assert.Equal(1, _prepared);
        var message = Assert.Single(_sent);
        Assert.Equal(_original.Phone, message.To);
        Assert.Equal(_original.Contact.ChannelId, message.ChannelId);
        Assert.Equal(_original.DeadlineUtc, message.ReplyExpiresAtUtc);
        Assert.Equal(_choice, Assert.Single(message.ListRows!).Id);
        Assert.Equal("Consulta ficticia", message.Body);
    }

    [Theory]
    [InlineData("last-withdraw")]
    [InlineData("ambiguous")]
    [InlineData("permission")]
    [InlineData("withdraw")]
    [InlineData("phone")]
    [InlineData("reverified")]
    [InlineData("channel")]
    [InlineData("expired")]
    [InlineData("draft")]
    [InlineData("denied")]
    [InlineData("other")]
    [InlineData("other-owner")]
    [InlineData("ordinary-button")]
    [InlineData("length")]
    public async Task Recheck_after_preparing_never_sends_a_stale_or_ambiguous_response(string change)
    {
        _change = change;
        var result = await SendReplyAsync();
        Assert.False(result.IsAccepted || result.IsUncertain || result.IsRetryable);
        Assert.Equal(1, _prepared);
        Assert.Empty(_sent);
    }

    [Theory]
    [InlineData("tenant")]
    [InlineData("unreserved")]
    [InlineData("stale-at-start")]
    [InlineData("other-reservation")]
    [InlineData("other-message")]
    [InlineData("injected")]
    [InlineData("window")]
    public async Task Only_a_current_platform_reservation_can_prepare_the_body(string reason)
    {
        if (reason == "other-reservation") _current = _original with { OutboxId = Guid.NewGuid() };
        if (reason == "other-message") _current = _original with { Key = new(_key.ChatId, Guid.NewGuid()) };
        if (reason == "window") _current = _original with { OccurredAtUtc = _clock.GetUtcNow().UtcDateTime.AddDays(-1) };
        var result = await SendReplyAsync(reason);
        Assert.False(result.IsAccepted);
        Assert.Equal(0, _prepared);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Dispatch_without_a_persisted_identifier_cannot_reach_transport()
    {
        var sender = new WhatsAppServiceRequestSender(this, [this], this, _clock);
        var payload = JsonSerializer.Serialize(_key);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendAsync(payload, Ct));
        Assert.False((await sender.SendWithReceiptAsync(payload, Ct)).IsAccepted);
        Assert.Equal(0, _prepared);
        Assert.Empty(_sent);
    }

    [Theory]
    [InlineData("held", 1, 1)]
    [InlineData("missing", 0, 0)]
    [InlineData("changed", 1, 0)]
    [InlineData("lease-expired", 1, 0)]
    public async Task The_same_live_lease_must_survive_preparation(string change, int prepared, int sent)
    {
        _change = change;
        if (change == "missing") _current = _original with { LeaseId = Guid.Empty };
        var receipt = await SendReplyAsync();
        Assert.Equal(prepared, _prepared);
        Assert.Equal(sent, _sent.Count);
        Assert.Equal(sent == 1, receipt.IsUncertain);
    }

    private Task<OutboxDeliveryReceipt> SendReplyAsync(string? reason = null) =>
        new WhatsAppServiceRequestSender(this, [this], this, _clock).SendWithReceiptAsync(reason == "injected"
                ? JsonSerializer.Serialize(new { _key.ChatId, _key.MessageId, Text = "otro" }) : JsonSerializer.Serialize(_key),
            reason == "tenant" ? Guid.NewGuid() : null, reason == "unreserved" ? Guid.Empty : _id,
            reason == "stale-at-start" ? Guid.NewGuid() : _original.LeaseId, Ct);

    public Task<bool> IsCurrentAsync(ServiceRequestReply reply, CancellationToken ct)
    {
        if (_change == "last-withdraw") _current = null;
        return Task.FromResult(_change != "permission");
    }

    public Task<WhatsAppServiceRequestRouteRow?> ReadAsync(ServiceRequestReplyKey key, Guid outboxId, CancellationToken ct) =>
        Task.FromResult(_current);

    public Task<ServiceRequestReply?> PrepareAsync(ServiceRequestReplyKey key, ServiceRequestContact contact, string language,
        CancellationToken ct)
    {
        _prepared++;
        var expires = _clock.GetUtcNow().UtcDateTime.AddHours(1);
        switch (_change)
        {
            case "changed": _current = _original with { LeaseId = Guid.NewGuid() }; break;
            case "lease-expired": _clock.Advance(TimeSpan.FromMinutes(1)); break;
            case "withdraw": _current = null; break;
            case "phone": _current = _original with { Phone = "+5493515550146" }; break;
            case "reverified": _current = _original with { Contact = contact with { VerifiedAtUtc = expires } }; break;
            case "channel": _current = _original with { PhoneNumberId = "1111" }; break;
            case "expired": _clock.Advance(TimeSpan.FromMinutes(10)); break;
            case "draft": expires = _clock.GetUtcNow().UtcDateTime; break;
            case "denied": return Task.FromResult<ServiceRequestReply?>(null);
            case "other": key = key with { MessageId = Guid.NewGuid() }; break;
            case "other-owner": contact = contact with { UserId = Guid.NewGuid() }; break;
        }
        var options = new Dictionary<string, string> { [_change == "ordinary-button" ? BotButtons.SignIn : _choice] = "Enviar" };
        if (_change == "ambiguous") options.Add("sr:" + Guid.NewGuid().ToString("N"), "enviar");
        return Task.FromResult<ServiceRequestReply?>(new(key, contact,
            _change == "length" ? new string('x', 1025) : "Consulta ficticia", options, expires));
    }

    public string Key => "whatsapp";

    Task<OutboxDeliveryReceipt> IChannelReceiptSender.SendWithReceiptAsync(string payload, Guid? organizationId, Guid messageId, CancellationToken cancellationToken)
    {
        Assert.Null(organizationId);
        Assert.Equal(_id, messageId);
        var message = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload)!;
        message.Validate();
        _sent.Add(message);
        return Task.FromResult(OutboxDeliveryReceipt.Uncertain("Unknown"));
    }

    Task<OutboxDeliveryReceipt> IChannelReceiptSender.SendWithReceiptAsync(string payload, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task IChannelSender.SendAsync(string payload, CancellationToken cancellationToken) => throw new NotSupportedException();
}
