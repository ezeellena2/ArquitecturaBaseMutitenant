using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;
namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppChannelsTests
{
    private static readonly DateTime NowUtc = new(2026, 10, 8, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Disabled_channels_enqueue_nothing_and_operator_is_email_only()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc, TimeSpan.Zero));
        var settings = new WhatsAppCodeQuotaTests.Settings { IsEnabled = false };
        var templates = new Templates(); var outbox = new Outbox();
        var login = new WhatsAppLoginCodeChannel(settings, null!, templates, outbox, clock);
        await login.EnqueueSignupAsync("+5491134567890", "123456", 10, null!, TestContext.Current.CancellationToken);
        await login.EnqueueVerificationAsync(Guid.NewGuid(), "+5491134567890", "123456", 10, null!, TestContext.Current.CancellationToken);
        await new WhatsAppAccountNoticeChannel(settings, templates, outbox, OutboxValidityPolicy.Default, clock).EnqueueAsync(null, "+5491134567890", new AccountNotice.AccountDeleted(), null!, TestContext.Current.CancellationToken);
        await new WhatsAppInvitationChannel(settings, templates, outbox).EnqueueAsync(InvitationDeliveryDestination.ForPhone(PhoneNumber.Create("+5491134567890").Value), Notice(), null!, null, TestContext.Current.CancellationToken);
        Assert.Equal(0, outbox.Calls);
        settings.IsEnabled = true;
        await new WhatsAppAccountNoticeChannel(settings, templates, outbox, OutboxValidityPolicy.Default, clock).EnqueueAsync(null, "+5491134567890",
            new AccountNotice.OperatorInvited(null, [], new DateTime(2026, 10, 8, 12, 0, 0, DateTimeKind.Utc), "UTC", "https://example.test/"), null!, TestContext.Current.CancellationToken);
        Assert.Equal(0, outbox.Calls);
    }
    [Fact]
    public async Task Export_link_cannot_be_enqueued_even_with_an_enabled_phone_channel()
    {
        var outbox = new Outbox();
        var settings = new WhatsAppCodeQuotaTests.Settings { IsEnabled = true };
        var channel = new WhatsAppAccountNoticeChannel(settings, new Templates(), outbox,
            OutboxValidityPolicy.Default, new FakeTimeProvider());
        var notice = new AccountNotice.DataExportReady(NowUtc.AddHours(48), "UTC", "https://example.test/cuenta");

        Assert.Null(await channel.EnqueueAsync(Guid.NewGuid(), "+5491134567890", notice, null!, TestContext.Current.CancellationToken));
        Assert.Equal(0, outbox.Calls);
    }

    [Fact]
    public async Task Verified_existing_phone_bypasses_new_country_policy_and_user_correlation_is_preserved()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc, TimeSpan.Zero));
        var settings = new WhatsAppCodeQuotaTests.Settings(); var templates = new Templates(); var outbox = new Outbox();
        var userId = Guid.NewGuid();
        var login = new WhatsAppLoginCodeChannel(settings, null!, templates, outbox, clock);
        login.EnqueueRenderedLoginCode(await login.RenderLoginCodeAsync("+14155552671", "123456", 10, null!, TestContext.Current.CancellationToken), 10, userId);
        Assert.Equal(userId, outbox.UserId);
        var invitation = new WhatsAppInvitationChannel(settings, templates, outbox);
        await invitation.EnqueueAsync(InvitationDeliveryDestination.ForPhone(PhoneNumber.Create("+14155552671").Value), Notice(), null!, userId, TestContext.Current.CancellationToken);
        await new WhatsAppAccountNoticeChannel(settings, templates, outbox, OutboxValidityPolicy.Default, clock).EnqueueAsync(userId, "+14155552671", new AccountNotice.AccountDeleted(), null!, TestContext.Current.CancellationToken);
        Assert.Equal(3, outbox.Calls);
        Assert.Equal(userId, outbox.UserId);
        Assert.Equal("whatsapp", outbox.Channel);
        await invitation.EnqueueAsync(InvitationDeliveryDestination.ForEmail(Email.Create("identity@example.test").Value), Notice(), null!, userId, TestContext.Current.CancellationToken);
        Assert.Equal(3, outbox.Calls);
    }
    /// <summary>
    /// ADR 0066: cada envío va detrás de lo anterior del mismo chat (el número que manda y el que recibe); el código contesta y
    /// sale antes que los avisos, y la invitación y los avisos de la cuenta esperan su turno con su vigencia obligatoria.
    /// </summary>
    [Fact]
    public async Task Each_send_is_ordered_by_its_chat_and_a_code_goes_before_the_notices()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc, TimeSpan.Zero));
        var settings = new WhatsAppCodeQuotaTests.Settings(); var templates = new Templates(); var outbox = new Outbox();
        var login = new WhatsAppLoginCodeChannel(settings, null!, templates, outbox, clock);
        login.EnqueueRenderedLoginCode(await login.RenderLoginCodeAsync("+14155552671", "123456", 10, null!, TestContext.Current.CancellationToken), 10);
        var invitationNotice = Notice();
        await new WhatsAppInvitationChannel(settings, templates, outbox).EnqueueAsync(
            InvitationDeliveryDestination.ForPhone(PhoneNumber.Create("+14155552671").Value), invitationNotice, null!, null, TestContext.Current.CancellationToken);
        await new WhatsAppAccountNoticeChannel(settings, templates, outbox, OutboxValidityPolicy.Default, clock).EnqueueAsync(null, "+14155552671", new AccountNotice.AccountDeleted(), null!,
            TestContext.Current.CancellationToken);
        Assert.Equal([OutboxPriority.Reply, OutboxPriority.Notice, OutboxPriority.Notice], outbox.Options.Select(value => value.Priority));
        Assert.All(outbox.Options, value => Assert.Equal("id|+14155552671", value.Destination));
        Assert.Equal([NowUtc.AddMinutes(10), invitationNotice.ExpiresAtUtc, NowUtc.AddHours(72)], outbox.Options.Select(value => value.DiscardAfterUtc));
    }

    /// <summary>
    /// Los avisos de la baja son de la cuenta, aunque la pida con una organización activa: van a la cola sin ninguna, para que cancelarla
    /// los encuentre. El aviso de algo que hizo una organización conserva la suya.
    /// </summary>
    [Fact]
    public async Task Only_the_notices_about_the_deletion_leave_the_active_organization_out()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc, TimeSpan.Zero));
        var outbox = new Outbox();
        var channel = new WhatsAppAccountNoticeChannel(new WhatsAppCodeQuotaTests.Settings(), new Templates(), outbox, OutboxValidityPolicy.Default, clock);
        AccountNotice[] notices =
        [
            new AccountNotice.DeletionRequested(NowUtc, NowUtc.AddDays(30), "UTC", "https://example.test/login"),
            new AccountNotice.DeletionCancelled(NowUtc, "UTC", "https://example.test/cuenta"),
            new AccountNotice.AccountDeleted(),
            new AccountNotice.ReviewLoginMethods("Delta", "https://example.test/cuenta"),
        ];
        foreach (var notice in notices)
            await channel.EnqueueAsync(Guid.NewGuid(), "+14155552671", notice, null!, TestContext.Current.CancellationToken);
        Assert.Equal([true, true, true, false], outbox.Options.Select(value => value.SuppressAmbientTenant));
    }

    [Fact]
    public void A_different_number_or_destination_is_another_chat()
    {
        var deadline = NowUtc.AddHours(24);
        var message = new WhatsAppOutboundMessage("pn-1", "+14155552671", "aviso", "es", []);
        Assert.NotEqual(message.QueueOptions(OutboxPriority.Reply, deadline).Destination, (message with { PhoneNumberId = "pn-2" }).QueueOptions(OutboxPriority.Reply, deadline).Destination);
        Assert.NotEqual(message.QueueOptions(OutboxPriority.Reply, deadline).Destination, (message with { To = "+14155552672" }).QueueOptions(OutboxPriority.Reply, deadline).Destination);
        Assert.Equal(OutboxPriority.Notice, message.QueueOptions(OutboxPriority.Notice, deadline).Priority);
    }

    private static InvitationNotice Notice() =>
        new("Delta", "Ana", NowUtc.AddDays(7), "UTC", "https://example.test/inv", false);

    private sealed class Outbox : IOutbox
    {
        public int Calls { get; private set; }
        public Guid? UserId { get; private set; }
        public string? Channel { get; private set; }
        public List<OutboxEnqueueOptions> Options { get; } = [];
        public Guid Enqueue(string channel, string payload, Guid? userId = null, OutboxEnqueueOptions? options = null)
        {
            Calls++; UserId = userId; Channel = channel; Options.Add(options ?? new OutboxEnqueueOptions());
            return Guid.CreateVersion7();
        }

        public Task<IReadOnlySet<Guid>> WithdrawAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct) => throw new NotSupportedException();
    }
    private sealed class Templates : IWhatsAppTemplateRenderer
    {
        public ValueTask<WhatsAppOutboundMessage> RenderCodeAsync(string destination, string code, int lifetimeMinutes,
            CultureProfile culture, CancellationToken ct) =>
            ValueTask.FromResult(new WhatsAppOutboundMessage("id", destination, "codigo_ingreso", "es", [code], code, true));
        public Task<WhatsAppOutboundMessage> RenderInvitationAsync(string destination, InvitationNotice notice, CultureProfile culture, CancellationToken ct) => Task.FromResult(new WhatsAppOutboundMessage("id", destination, "invitacion_organizacion", "es", []));
        public Task<WhatsAppOutboundMessage?> RenderNoticeAsync(string destination, AccountNotice notice, CultureProfile culture, CancellationToken ct) => Task.FromResult<WhatsAppOutboundMessage?>(new("id", destination, "cuenta_eliminada", "es", []));
    }
}
