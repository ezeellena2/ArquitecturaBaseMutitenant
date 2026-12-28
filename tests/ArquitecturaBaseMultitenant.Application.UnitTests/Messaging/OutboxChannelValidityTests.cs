using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Messaging;

/// <summary>
/// ADR 0066 (enmienda 2026-12-08, KAN-471): comprueba las cinco vigencias por defecto de <see cref="IOutboxValidityPolicy"/>,
/// el cálculo desde <c>NotBeforeUtc ?? CreatedAtUtc</c> con recorte opcional a ventana externa y los plazos de los canales de correo.
/// </summary>
public sealed class OutboxChannelValidityTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 8, 15, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Policy_exposes_the_five_approved_default_periods_and_counts_from_not_before_or_created()
    {
        IOutboxValidityPolicy policy = OutboxValidityPolicy.Default;
        var periods = await policy.GetPeriodsAsync(Ct);

        Assert.Equal(TimeSpan.FromMinutes(15), periods.BotAutoReply);
        Assert.Equal(TimeSpan.FromHours(24), periods.ChatAndTemplates);
        Assert.Equal(TimeSpan.FromHours(24), periods.Broadcasts);
        Assert.Equal(TimeSpan.FromHours(24), periods.AccountNoticesAndAlerts);
        Assert.Equal(TimeSpan.FromHours(72), periods.MandatoryLegalNotices);

        // Sin NotBeforeUtc cuenta desde CreatedAtUtc.
        Assert.Equal(
            NowUtc.AddMinutes(15),
            await policy.ResolveDeadlineUtcAsync(OutboxValidityCategory.BotAutoReply, NowUtc, Ct));

        // Programado 48 h a futuro: vence a NotBeforeUtc + 24 h (= +72 h), nunca antes de salir.
        var scheduledUtc = NowUtc.AddHours(48);
        Assert.Equal(
            scheduledUtc.AddHours(24),
            await policy.ResolveDeadlineUtcAsync(OutboxValidityCategory.Broadcasts, NowUtc, Ct, notBeforeUtc: scheduledUtc));

        // Un NotBeforeUtc en el pasado no acorta la vigencia desde CreatedAtUtc.
        Assert.Equal(
            NowUtc.AddHours(24),
            await policy.ResolveDeadlineUtcAsync(OutboxValidityCategory.Broadcasts, NowUtc, Ct, notBeforeUtc: NowUtc.AddMinutes(-5)));

        // Si la ventana de 24 h de Meta cierra antes que el plazo de la categoría, recorta al cierre de la ventana.
        var windowClosesAtUtc = NowUtc.AddMinutes(5);
        Assert.Equal(
            windowClosesAtUtc,
            await policy.ResolveDeadlineUtcAsync(OutboxValidityCategory.BotAutoReply, NowUtc, Ct, capAtUtc: windowClosesAtUtc));
    }

    [Fact]
    public async Task Email_login_codes_invitations_and_account_notices_assign_their_required_deadlines()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc, TimeSpan.Zero));
        var outbox = new RecordingOutbox();
        var templates = EmailRendererStub();
        var culture = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync("es-AR", Ct);

        using var provider = BuildEmailChannelsProvider(clock, outbox, templates);

        // 1. Códigos de correo: 10 minutos (lifetimeMinutes) con prioridad Reply.
        var loginChannel = provider.GetServices<ILoginCodeChannel>().Single(channel => channel.Key == OutboxChannel.Email);
        var rendered = await loginChannel.RenderLoginCodeAsync("ana@example.test", "123456", 10, culture, Ct);
        loginChannel.EnqueueRenderedLoginCode(rendered, 10);
        await loginChannel.EnqueueSignupAsync("ana@example.test", "123456", 10, culture, Ct);
        await loginChannel.EnqueueVerificationAsync(Guid.NewGuid(), "ana@example.test", "123456", 10, culture, Ct);

        Assert.Equal(3, outbox.Options.Count);
        Assert.All(outbox.Options, option =>
        {
            Assert.Equal(OutboxPriority.Reply, option.Priority);
            Assert.Equal(NowUtc.AddMinutes(10), option.DiscardAfterUtc);
        });

        outbox.Options.Clear();

        // 2. Invitación por correo: ExpiresAtUtc de la invitación.
        var invitationExpiresUtc = NowUtc.AddDays(7);
        var invitationChannel = provider.GetServices<IInvitationChannel>().Single(channel => channel.Key == InvitationChannel.Email);
        await invitationChannel.EnqueueAsync(
            InvitationDeliveryDestination.ForEmail(Domain.ValueObjects.Email.Create("invitada@example.test").Value),
            new InvitationNotice("Delta", "Ana", invitationExpiresUtc, "UTC", "https://example.test/inv", true),
            culture,
            null,
            Ct);

        var invitationOption = Assert.Single(outbox.Options);
        Assert.Equal(OutboxPriority.Notice, invitationOption.Priority);
        Assert.Equal(invitationExpiresUtc, invitationOption.DiscardAfterUtc);

        outbox.Options.Clear();

        // 3. Avisos de cuenta por correo: invitación de operador (su ExpiresAtUtc), avisos estándar (24 h) y legales obligatorios (72 h).
        var noticeChannel = provider.GetServices<IAccountNoticeChannel>().Single(channel => channel.Key == OutboxChannel.Email);
        var operatorExpiresUtc = NowUtc.AddDays(3);
        await noticeChannel.EnqueueAsync(
            null,
            "operador@example.test",
            new AccountNotice.OperatorInvited("Admin", [], operatorExpiresUtc, "UTC", "https://example.test/op"),
            culture,
            Ct);
        await noticeChannel.EnqueueAsync(
            Guid.NewGuid(),
            "ana@example.test",
            new AccountNotice.LoginMethodChanged(LoginMethodChange.Added, LoginMethodType.Email, "a***@example.test", NowUtc, "UTC", "https://example.test/me"),
            culture,
            Ct);
        await noticeChannel.EnqueueAsync(
            Guid.NewGuid(),
            "ana@example.test",
            new AccountNotice.DeletionRequested(NowUtc, NowUtc.AddDays(30), "UTC", "https://example.test/me"),
            culture,
            Ct);
        await noticeChannel.EnqueueAsync(
            Guid.NewGuid(),
            "ana@example.test",
            new AccountNotice.AccountDeleted(),
            culture,
            Ct);

        Assert.Equal(
            [operatorExpiresUtc, NowUtc.AddHours(24), NowUtc.AddHours(72), NowUtc.AddHours(72)],
            outbox.Options.Select(option => option.DiscardAfterUtc));
    }

    [Fact]
    public async Task Export_notice_is_global_and_expires_at_the_link_deadline_even_if_the_default_is_shorter()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc, TimeSpan.Zero));
        var outbox = new RecordingOutbox();
        var channel = new EmailAccountNoticeChannel(EmailRendererStub(), outbox, OutboxValidityPolicy.Default, clock);
        var culture = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync("es-AR", Ct);
        var notice = new AccountNotice.DataExportReady(NowUtc.AddHours(48), "UTC", "https://example.test/cuenta");
        clock.Advance(TimeSpan.FromHours(1));
        await channel.EnqueueAsync(Guid.NewGuid(), "ana@example.test", notice, culture, Ct);
        var options = Assert.Single(outbox.Options);
        Assert.Equal(AccountNotice.DataExportReady.PolicyKey,
            System.Text.Json.JsonSerializer.Deserialize<EmailMessage>(outbox.LastPayload!)!.DispatchPolicy);
        Assert.Equal(notice.ExpiresAtUtc, options.DiscardAfterUtc);
        Assert.True(options.SuppressAmbientTenant);
        await Assert.ThrowsAsync<ArgumentException>(() => channel.EnqueueAsync(Guid.NewGuid(), "ana@example.test",
            notice with { ExpiresAtUtc = DateTime.SpecifyKind(notice.ExpiresAtUtc, DateTimeKind.Unspecified) }, culture, Ct));
    }

    private static ServiceProvider BuildEmailChannelsProvider(
        TimeProvider clock,
        IOutbox outbox,
        IEmailTemplateRenderer templates)
    {
        var services = new ServiceCollection();
        services.AddSingleton(clock);
        services.AddSingleton(outbox);
        services.AddSingleton(templates);
        services.AddSingleton<IOutboxValidityPolicy>(OutboxValidityPolicy.Default);
        services.AddTransient<ILoginCodeChannel, EmailLoginCodeChannel>();
        services.AddTransient<IInvitationChannel, EmailInvitationChannel>();
        services.AddTransient<IAccountNoticeChannel, EmailAccountNoticeChannel>();
        return services.BuildServiceProvider();
    }

    private static IEmailTemplateRenderer EmailRendererStub()
    {
        var dummyMessage = new EmailMessage("dest@example.test", "Asunto", "<p>Hola</p>", "Hola");
        return InterfaceStub.Of<IEmailTemplateRenderer>(new()
        {
            [nameof(IEmailTemplateRenderer.RenderLoginCodeAsync)] = _ => Task.FromResult(dummyMessage),
            [nameof(IEmailTemplateRenderer.RenderSignupCodeAsync)] = _ => Task.FromResult(dummyMessage),
            [nameof(IEmailTemplateRenderer.RenderVerifyEmailCodeAsync)] = _ => Task.FromResult(dummyMessage),
            [nameof(IEmailTemplateRenderer.RenderInvitationAsync)] = _ => Task.FromResult(dummyMessage),
            [nameof(IEmailTemplateRenderer.RenderAccountNoticeAsync)] = _ => Task.FromResult(dummyMessage),
        });
    }

    private sealed class RecordingOutbox : IOutbox
    {
        public string? LastPayload { get; private set; }
        public List<OutboxEnqueueOptions> Options { get; } = [];

        public Guid Enqueue(string channel, string payload, Guid? userId = null, OutboxEnqueueOptions? options = null)
        {
            LastPayload = payload;
            Options.Add(options ?? new OutboxEnqueueOptions());
            return Guid.CreateVersion7();
        }

        public Task<IReadOnlySet<Guid>> WithdrawAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
