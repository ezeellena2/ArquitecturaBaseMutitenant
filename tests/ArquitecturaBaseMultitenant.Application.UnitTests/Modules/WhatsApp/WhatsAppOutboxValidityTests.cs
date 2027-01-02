using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Settings;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// ADR 0066 (enmienda 2026-12-08, KAN-471): comprueba <see cref="OutboxEnqueueOptions.DiscardAfterUtc"/> obligatorio en todos los
/// canales emisores del módulo WhatsApp (códigos 10 min, invitaciones su <c>ExpiresAtUtc</c>, avisos 24 h / legales 72 h, alerta de
/// chats esperando 24 h, bots 15 min recortados al cierre de ventana de 24 h de Meta, chat/plantillas 24 h con recorte a ventana,
/// Flows con <c>Min(session.ExpiresAtUtc, ReplyExpiresAtUtc)</c> y difusiones desde <c>NotBeforeUtc ?? CreatedAtUtc</c>).
/// </summary>
public sealed class WhatsAppOutboxValidityTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 8, 18, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_codes_invitations_account_notices_and_waiting_alerts_assign_their_deadlines()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc, TimeSpan.Zero));
        var outbox = new RecordingOutbox();
        var settings = new WhatsAppCodeQuotaTests.Settings { IsEnabled = true };
        var templates = new StubTemplateRenderer();
        var catalog = new JsonReferenceDataCatalog();
        var culture = await new CultureProfiles(catalog).LoadAsync("es-AR", Ct);

        // 1. Código de ingreso por WhatsApp: 10 minutos (lifetimeMinutes).
        var login = new WhatsAppLoginCodeChannel(settings, null!, templates, outbox, clock);
        await login.EnqueueSignupAsync("+5491134567890", "123456", 10, culture, Ct);
        Assert.Equal(NowUtc.AddMinutes(10), Assert.Single(outbox.Options).DiscardAfterUtc);
        outbox.Options.Clear();

        // 2. Invitación por WhatsApp: ExpiresAtUtc de la invitación.
        var invitationExpiresUtc = NowUtc.AddDays(5);
        var invitation = new WhatsAppInvitationChannel(settings, templates, outbox);
        await invitation.EnqueueAsync(
            InvitationDeliveryDestination.ForPhone(PhoneNumber.Create("+5491134567890").Value),
            new InvitationNotice("Delta", "Ana", invitationExpiresUtc, "UTC", "https://example.test/inv", false),
            culture,
            null,
            Ct);
        Assert.Equal(invitationExpiresUtc, Assert.Single(outbox.Options).DiscardAfterUtc);
        outbox.Options.Clear();

        // 3. Avisos de cuenta por WhatsApp: estándar 24 h y legales de baja 72 h.
        var accountNotices = new WhatsAppAccountNoticeChannel(settings, templates, outbox, OutboxValidityPolicy.Default, clock);
        await accountNotices.EnqueueAsync(null, "+5491134567890", new AccountNotice.RecoveryApproved("https://example.test/login"), culture, Ct);
        await accountNotices.EnqueueAsync(null, "+5491134567890",
            new AccountNotice.DeletionRequested(NowUtc, NowUtc.AddDays(30), "UTC", "https://example.test/me"), culture, Ct);
        await accountNotices.EnqueueAsync(null, "+5491134567890", new AccountNotice.AccountDeleted(), culture, Ct);
        Assert.Equal(
            [NowUtc.AddHours(24), NowUtc.AddHours(72), NowUtc.AddHours(72)],
            outbox.Options.Select(option => option.DiscardAfterUtc));
        outbox.Options.Clear();

        // 4. Alerta de «Chats esperando» por correo: 24 h.
        var agentId = Guid.CreateVersion7();
        var teamId = Guid.CreateVersion7();
        var activeUser = new UserAccountRow(
            agentId,
            "Ana",
            "es-AR",
            "UTC",
            UserStatus.Active,
            IsPlatformOperator: true,
            Email.Create("ana@example.test").Value,
            LastBusinessTenantId: null);
        var waitingPolicy = new WhatsAppWaitingNoticePolicy(EnabledModulePolicy(clock, Guid.CreateVersion7()), InterfaceStub.Of<ITenantReader>([]),
            new FakeTenantContext(), null!, null!, InterfaceStub.Of<IWhatsAppTeamReader>([]),
            new WhatsAppAttendancePolicy(
                InterfaceStub.Of<IUserStatusReader>(new()
                {
                    [nameof(IUserStatusReader.ListActiveAsync)] = _ => Task.FromResult<IReadOnlyCollection<Guid>>([agentId]),
                }),
                InterfaceStub.Of<IRoleReader>([]),
                InterfaceStub.Of<IPlatformPermissionService>(new()
                {
                    [nameof(IPlatformPermissionService.HasPermissionAsync)] = _ => Task.FromResult(true),
                })),
            clock);
        var waitingNotifier = new WhatsAppWaitingNotifier(
            waitingPolicy,
            InterfaceStub.Of<IUserRepository>(new()
            {
                [nameof(IUserRepository.GetByIdAsync)] = _ => Task.FromResult<UserAccountRow?>(activeUser),
            }),
            InterfaceStub.Of<IWhatsAppWaitingEmailRenderer>(new()
            {
                [nameof(IWhatsAppWaitingEmailRenderer.RenderAsync)] = _ =>
                    Task.FromResult(new EmailMessage("ana@example.test", "Chats esperando", "<p>1</p>", "1")),
            }),
            outbox,
            InterfaceStub.Of<IPublicOrigin>(new()
            {
                [nameof(IPublicOrigin.Absolute)] = args => $"https://example.test/{args[0]}",
            }),
            InterfaceStub.Of<ITenantReader>([]),
            new FakeTenantContext(),
            InterfaceStub.Of<IPlatformSettingsReader>(new()
            {
                [nameof(IPlatformSettingsReader.FindBrandingAsync)] = _ =>
                    Task.FromResult(new PlatformBrandingRow("Mi Plataforma", "Mi Plataforma", null)),
            }));
        var waitingService = new WhatsAppWaitingNoticeService(
            InterfaceStub.Of<IWhatsAppTeamNoticeRepository>(new()
            {
                [nameof(IWhatsAppTeamNoticeRepository.LockAsync)] = _ => Task.CompletedTask,
                [nameof(IWhatsAppTeamNoticeRepository.ListAsync)] = _ => Task.FromResult<IReadOnlyList<WhatsAppTeamNoticeBase>>([]),
                [nameof(IWhatsAppTeamNoticeRepository.Add)] = _ => null,
            }),
            InterfaceStub.Of<IWhatsAppTeamReader>(new()
            {
                [nameof(IWhatsAppTeamReader.ListNotifyingAsync)] = _ => Task.FromResult<IReadOnlyList<WhatsAppTeamRow>>(
                    [new WhatsAppTeamRow(teamId, "Soporte", WhatsAppInbox.Customers, [agentId], 15, 1)]),
            }),
            InterfaceStub.Of<IWhatsAppConversationReader>(new()
            {
                [nameof(IWhatsAppConversationReader.ListWaitingAsync)] = _ => Task.FromResult<IReadOnlyList<WhatsAppWaitingRow>>(
                    [new WhatsAppWaitingRow(teamId, 2, NowUtc.AddMinutes(-20))]),
            }),
            waitingNotifier,
            waitingPolicy,
            triggers: null!,
            OutboxValidityPolicy.Default,
            new FakeUnitOfWork(),
            clock,
            NullLogger<WhatsAppWaitingNoticeService>.Instance);

        var waitingResult = await waitingService.NotifyPlatformAsync(signal: null, Ct);
        Assert.True(waitingResult.IsSuccess);
        Assert.Equal(NowUtc.AddHours(24), Assert.Single(outbox.Options).DiscardAfterUtc);
        // En esas 24 horas algo puede cambiar: el correo dice con qué bandeja se vuelve a comprobar antes de salir.
        Assert.Equal("whatsapp.waiting.platform", JsonSerializer.Deserialize<EmailMessage>(outbox.Payloads[^1])!.DispatchPolicy);
    }

    [Fact]
    public async Task Bots_use_fifteen_minutes_and_cap_to_meta_twenty_four_hour_window_when_closing_sooner()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc, TimeSpan.Zero));
        var zones = new TimeZoneService(clock);
        var catalog = new JsonReferenceDataCatalog();
        var outbox = new RecordingOutbox();
        var tenantId = Guid.CreateVersion7();

        var botResolver = new WhatsAppBotResolver(
            InterfaceStub.Of<ITenantSettingsReader>(new()
            {
                [nameof(ITenantSettingsReader.FindCurrentAsync)] = _ =>
                    Task.FromResult<TenantSettingsRow?>(new TenantSettingsRow(tenantId, "es-AR", "UTC", "ARS", "Delta")),
            }),
            catalog,
            catalog,
            OutboxValidityPolicy.Default,
            InterfaceStub.Of<IPlatformWhatsAppBotRepository>(new()
            {
                [nameof(IPlatformWhatsAppBotRepository.GetAsync)] = _ => Task.FromResult<PlatformWhatsAppBot?>(null),
            }));

        var channelRepo = InterfaceStub.Of<IWhatsAppChannelRepository>(new()
        {
            [nameof(IWhatsAppChannelRepository.GetUsageAsync)] = _ => Task.FromResult<WhatsAppChannelUsage?>(null),
        });

        var inboundChannel = new WhatsAppInboundChannel(
            Guid.CreateVersion7(),
            tenantId,
            "pn-bot",
            WhatsAppNumberStatus.Connected,
            ConsultationsEnabled: true,
            "UTC");
        var contact = WhatsAppContact.Create(PhoneNumber.Create("+5491134567890").Value, NowUtc);
        var inboundMessage = WhatsAppMessage.Create(
            "pn-bot",
            "wamid-in",
            "inbound",
            WhatsAppMessageDirection.Inbound,
            WhatsAppMessageKind.Text,
            WhatsAppMessageStatus.Pending,
            NowUtc,
            NowUtc,
            contact.Id);
        var inboundContext = new WhatsAppInboundContext(inboundMessage, contact, null, null, false, Channel: inboundChannel);

        // 1. Bot de ingreso (Plataforma): ventana amplia (24 h) -> 15 min; ventana a 4 min de cerrar -> recortado a +4 min.
        var signIn = new WhatsAppSignInReplyIssuer(
            new WhatsAppCodeQuotaTests.Settings { IsEnabled = true },
            outbox,
            InterfaceStub.Of<IPublicOrigin>(new()
            {
                ["get_Value"] = _ => "https://example.test/",
            }),
            InterfaceStub.Of<IPlatformSettingsReader>(new()
            {
                [nameof(IPlatformSettingsReader.FindAsync)] = _ => Task.FromResult<PlatformSettingsRow?>(
                    new PlatformSettingsRow(ConsumerSignupMode.Closed, BusinessSignupMode.Open, 5, 30)),
                [nameof(IPlatformSettingsReader.FindBrandingAsync)] = _ =>
                    Task.FromResult(new PlatformBrandingRow("Mi Sitio", "Mi Sitio", null)),
            }),
            new WhatsAppBotReplyBuilder(catalog),
            new WhatsAppSettingsResolver(
                InterfaceStub.Of<IWhatsAppSettingsReader>([]),
                new WhatsAppCodeQuotaTests.Settings(),
                new ModuleLimitResolver([]),
                new FakeTenantContext()),
            OutboxValidityPolicy.Default,
            clock);

        await signIn.IssueAsync(inboundContext, "+5491134567890", NowUtc.AddHours(24), consultations: false, Ct);
        await signIn.IssueAsync(inboundContext, "+5491134567890", NowUtc.AddMinutes(4), consultations: false, Ct);
        Assert.Equal([NowUtc.AddMinutes(15), NowUtc.AddMinutes(4)], outbox.Options.Select(o => o.DiscardAfterUtc));
        outbox.Options.Clear();

        var teamGuard = new WhatsAppTeamGuard(
            InterfaceStub.Of<IWhatsAppTeamRepository>([]),
            InterfaceStub.Of<IPlatformWhatsAppTeamRepository>([]),
            InterfaceStub.Of<IWhatsAppTeamReader>([]));

        // 2. Bot de consultas de Plataforma: 15 min y recorte a +6 min.
        var platformBotWriter = new PlatformWhatsAppBotWriter(
            botResolver,
            new PlatformWhatsAppServiceRequestWriter([]),
            InterfaceStub.Of<IPlatformWhatsAppChatRepository>(new()
            {
                [nameof(IPlatformWhatsAppChatRepository.Add)] = _ => null,
            }),
            teamGuard,
            channelRepo,
            signIn,
            zones,
            outbox,
            clock);

        var platChatWide = PlatformWhatsAppChat.Create(inboundChannel.Id, PhoneNumber.Create("+5491134567890").Value, NowUtc);
        platChatWide.RecordInbound(NowUtc, "Hola");
        await platformBotWriter.RespondAsync(inboundContext, platChatWide, newConversation: true, selected: null, Ct);

        var platChatClosing = PlatformWhatsAppChat.Create(inboundChannel.Id, PhoneNumber.Create("+5491134567890").Value, NowUtc.AddHours(-24));
        platChatClosing.RecordInbound(NowUtc.AddHours(-24).AddMinutes(6), "Hola");
        await platformBotWriter.RespondAsync(inboundContext, platChatClosing, newConversation: true, selected: null, Ct);

        Assert.Equal([NowUtc.AddMinutes(15), NowUtc.AddMinutes(6)], outbox.Options.Select(o => o.DiscardAfterUtc));
        outbox.Options.Clear();

        // 3. Bot de atención de organización: 15 min y recorte a +3 min.
        var attentionBotWriter = new WhatsAppAttentionBotWriter(
            InterfaceStub.Of<IWhatsAppBotRepository>(new()
            {
                [nameof(IWhatsAppBotRepository.GetAsync)] = _ => Task.FromResult<WhatsAppBot?>(null),
            }),
            botResolver,
            InterfaceStub.Of<IWhatsAppChatRepository>(new()
            {
                [nameof(IWhatsAppChatRepository.Add)] = _ => null,
            }),
            teamGuard,
            channelRepo,
            zones,
            outbox,
            new WhatsAppConversationLinkWriter(
                InterfaceStub.Of<IWhatsAppConversationLinkRepository>(new()
                {
                    [nameof(IWhatsAppConversationLinkRepository.GetByChatAsync)] = _ => Task.FromResult<WhatsAppConversationLink?>(null),
                }),
                InterfaceStub.Of<IUserTenantAccessReader>([]),
                InterfaceStub.Of<ITenantSettingsReader>([]),
                channelRepo,
                InterfaceStub.Of<IUserLookup>([]),
                null!),
            clock);

        var customer = WhatsAppCustomer.Create(PhoneNumber.Create("+5491134567890").Value, NowUtc);
        var orgChatWide = WhatsAppChat.ForCustomer(inboundChannel.Id, PhoneNumber.Create("+5491134567890").Value, customer.Id, NowUtc);
        orgChatWide.RecordInbound(NowUtc, "Hola");
        await attentionBotWriter.RespondAsync(inboundContext, orgChatWide, customer, newConversation: true, NowUtc, isUnsubscribe: false, Ct);

        var orgChatClosing = WhatsAppChat.ForCustomer(inboundChannel.Id, PhoneNumber.Create("+5491134567890").Value, customer.Id, NowUtc.AddHours(-24));
        orgChatClosing.RecordInbound(NowUtc.AddHours(-24).AddMinutes(3), "Hola");
        await attentionBotWriter.RespondAsync(inboundContext, orgChatClosing, customer, newConversation: true, NowUtc, isUnsubscribe: false, Ct);

        Assert.Equal([NowUtc.AddMinutes(15), NowUtc.AddMinutes(3)], outbox.Options.Select(o => o.DiscardAfterUtc));
    }

    [Fact]
    public async Task Chat_replies_templates_and_flows_assign_their_deadlines()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc, TimeSpan.Zero));
        var zones = new TimeZoneService(clock);
        var outbox = new RecordingOutbox();
        var tenantId = Guid.CreateVersion7();

        var connectedChannel = WhatsAppChannel.Connect(
            tenantId,
            companyId: null,
            "pn-chat",
            "waba-chat",
            PhoneNumber.Create("+5491130000001").Value,
            "Atención",
            coexistence: false,
            hasPayment: true,
            WhatsAppChannelSource.Signup,
            "UTC",
            NowUtc);

        var templateId = Guid.CreateVersion7();
        var replyIssuer = new WhatsAppReplyIssuer(
            InterfaceStub.Of<IWhatsAppChannelRepository>(new()
            {
                [nameof(IWhatsAppChannelRepository.GetAsync)] = _ => Task.FromResult<WhatsAppChannel?>(connectedChannel),
            }),
            zones,
            outbox,
            InterfaceStub.Of<IWhatsAppTemplateReader>(new()
            {
                [nameof(IWhatsAppTemplateReader.FindAsync)] = _ => Task.FromResult<WhatsAppTemplateRow?>(
                    new WhatsAppTemplateRow(
                        templateId,
                        "recordatorio",
                        "recordatorio_1",
                        "es-AR",
                        "es_AR",
                        WhatsAppTemplateCategory.Utility,
                        HasUnsubscribeButton: false,
                        "Hola",
                        [],
                        WhatsAppTemplateStatus.Approved,
                        null,
                        NowUtc,
                        1)),
                [nameof(IWhatsAppTemplateReader.IsApprovedInAsync)] = _ => Task.FromResult(true),
            }),
            InterfaceStub.Of<IWhatsAppCustomerRepository>([]),
            OutboxValidityPolicy.Default,
            clock);

        // 1. Respuesta libre de chat con ventana cerrando en 2 h -> recortada al cierre de la ventana (+2 h).
        var memberId = Guid.CreateVersion7();
        var closingChat = WhatsAppChat.ForMember(connectedChannel.Id, PhoneNumber.Create("+5491134567890").Value, memberId, NowUtc.AddHours(-22));
        closingChat.RecordInbound(NowUtc.AddHours(-22), "Consulta");
        var replyResult = await replyIssuer.IssueAsync(closingChat, "Te respondo", Ct);
        Assert.True(replyResult.IsSuccess);
        Assert.Equal(NowUtc.AddHours(2), Assert.Single(outbox.Options).DiscardAfterUtc);
        outbox.Options.Clear();

        // 2. Plantilla en chat (incluso con ventana cerrada): 24 h completas.
        var closedWindowChat = WhatsAppChat.ForMember(connectedChannel.Id, PhoneNumber.Create("+5491134567890").Value, memberId, NowUtc.AddDays(-3));
        var templateResult = await replyIssuer.IssueTemplateAsync(closedWindowChat, platform: false, templateId, [], Ct);
        Assert.True(templateResult.IsSuccess);
        Assert.Equal(NowUtc.AddHours(24), Assert.Single(outbox.Options).DiscardAfterUtc);
        outbox.Options.Clear();

        // 3. Flow por WhatsApp: Min(session.ExpiresAtUtc, ReplyExpiresAtUtc).
        var tenantContext = new FakeTenantContext { TenantId = tenantId };
        var flowSessionHours = 12;
        var flowSettings = new WhatsAppSettingsResolver(
            InterfaceStub.Of<IWhatsAppSettingsReader>(new()
            {
                [nameof(IWhatsAppSettingsReader.FindOrganizationAsync)] = _ =>
                    Task.FromResult<WhatsAppOrganizationSettingsRow?>(new WhatsAppOrganizationSettingsRow(90, 1u, flowSessionHours)),
                [nameof(IWhatsAppSettingsReader.FindPlatformAsync)] = _ =>
                    Task.FromResult<WhatsAppPlatformSettingsRow?>(null),
            }),
            new WhatsAppCodeQuotaTests.Settings(),
            new ModuleLimitResolver([new WhatsAppModuleLimitContributor(InterfaceStub.Of<IWhatsAppSettingsReader>(new()
            {
                [nameof(IWhatsAppSettingsReader.FindPlatformAsync)] = _ => Task.FromResult<WhatsAppPlatformSettingsRow?>(null),
            }))]),
            tenantContext);

        var flowChat = WhatsAppChat.ForMember(connectedChannel.Id, PhoneNumber.Create("+5491134567890").Value, memberId, NowUtc);
        flowChat.RecordInbound(NowUtc, "Mandame el formulario");
        var sendPolicy = new WhatsAppFormSendPolicy(
            InterfaceStub.Of<IWhatsAppConversationReader>(new()
            {
                [nameof(IWhatsAppConversationReader.ExistsPendingOutboundAsync)] = _ => Task.FromResult(false),
            }),
            InterfaceStub.Of<IWhatsAppChannelReader>([]),
            InterfaceStub.Of<IWhatsAppChannelRepository>(new()
            {
                [nameof(IWhatsAppChannelRepository.GetAsync)] = _ => Task.FromResult<WhatsAppChannel?>(connectedChannel),
            }),
            InterfaceStub.Of<IActiveMemberPhoneReader>(new()
            {
                [nameof(IActiveMemberPhoneReader.FindMemberUserIdAsync)] = _ => Task.FromResult<Guid?>(memberId),
            }),
            zones,
            InterfaceStub.Of<IUserDisplayNameReader>([]),
            InterfaceStub.Of<ICurrentUser>(new()
            {
                ["get_UserId"] = _ => (Guid?)memberId,
            }),
            clock);
        var flowChats = InterfaceStub.Of<IWhatsAppChatRepository>(new()
        {
            [nameof(IWhatsAppChatRepository.LockAssigneesAsync)] = _ => Task.CompletedTask,
            [nameof(IWhatsAppChatRepository.GetForUpdateAsync)] = _ => Task.FromResult<WhatsAppChat?>(flowChat),
            [nameof(IWhatsAppChatRepository.Add)] = _ => null,
        });
        var flowNotices = new WhatsAppLiveNoticeIssuer(new RecordingWhatsAppLiveNoticeOutbox(), tenantContext,
            InterfaceStub.Of<IWhatsAppConversationReader>(new()
            {
                [nameof(IWhatsAppConversationReader.ListLiveNoticeRoutesAsync)] = _ =>
                    Task.FromResult<IReadOnlyList<WhatsAppLiveNoticeRouteRow>>([]),
            }));
        var flowIssuer = new WhatsAppFormIssuer(
            flowChats,
            InterfaceStub.Of<IWhatsAppFlowSessionRepository>(new()
            {
                [nameof(IWhatsAppFlowSessionRepository.Add)] = _ => null,
            }),
            new WhatsAppAttendancePolicy(
                InterfaceStub.Of<IUserStatusReader>([]),
                InterfaceStub.Of<IRoleReader>([]),
                InterfaceStub.Of<IPlatformPermissionService>([])),
            sendPolicy,
            new WhatsAppFlowSessionBuilder(
                InterfaceStub.Of<IPayloadProtector>(new()
                {
                    [nameof(IPayloadProtector.Protect)] = args => $"enc:{args[0]}",
                }),
                InterfaceStub.Of<ISecureTokenGenerator>(new()
                {
                    [nameof(ISecureTokenGenerator.Generate)] = _ => "raw-flow-token-1234567890",
                    [nameof(ISecureTokenGenerator.Hash)] = _ => new string('f', 64),
                }),
                tenantContext),
            flowSettings,
            new WhatsAppConversationMessageWriter(flowChats, null!, new WhatsAppConversationLinkWriter(
                InterfaceStub.Of<IWhatsAppConversationLinkRepository>(new()
                {
                    [nameof(IWhatsAppConversationLinkRepository.GetByChatAsync)] = _ => Task.FromResult<WhatsAppConversationLink?>(null),
                }),
                InterfaceStub.Of<IUserTenantAccessReader>([]),
                InterfaceStub.Of<ITenantSettingsReader>([]),
                InterfaceStub.Of<IWhatsAppChannelRepository>([]),
                InterfaceStub.Of<IUserLookup>([]), flowNotices), flowNotices, null!,
                // El chat no tiene equipo: tomarlo no mira la espera de nadie.
                new WhatsAppWaitingNoticeTriggerIssuer(tenantContext, null!, null!, null!, null!, null!, flowNotices, clock)),
            outbox);

        var version = new StructuredFormVersion(
            DefinitionId: Guid.NewGuid(),
            VersionId: Guid.NewGuid(),
            Number: 1,
            Prefix: "ENC",
            Name: "Encuesta",
            Audience: StructuredFormAudience.Both,
            SubmitLabel: "Enviar",
            Questions:
            [
                new StructuredFormQuestion(Guid.NewGuid(), StructuredQuestionType.YesNo, "¿Conforme?", null, true,
                    null, null, null, null, null, null, []),
            ],
            Titles: [],
            ContentHash: new string('e', 64));
        var sendable = new StructuredSendableForm(version, new Dictionary<Guid, IReadOnlyList<StructuredOfferedOption>>(), []);
        var binding = new WhatsAppFlowBindingRow(
            Guid.NewGuid(),
            Guid.NewGuid(),
            sendable.Version.VersionId,
            connectedChannel.WabaId,
            "meta-flow-1",
            "Encuesta · v1",
            WhatsAppFlowPublicationStep.Verify,
            WhatsAppFlowBindingState.Published,
            WhatsAppFlowLimits.Profile,
            new string('a', 64),
            """{"profile":"flow-static-7.3-r9","fields":[]}""",
            null);

        // Caso A: sesión de 12 h dentro de ventana de 24 h -> DiscardAfterUtc = session.ExpiresAtUtc (+12 h).
        var verifiedWide = new WhatsAppVerifiedFormSend(
            connectedChannel,
            ReplyExpiresAtUtc: NowUtc.AddHours(24),
            new StructuredRecipient(StructuredRecipientKind.Member, memberId, null),
            "Operador");
        var committedWide = await flowIssuer.CommitAsync(
            new WhatsAppLockedFormSend(flowChat, verifiedWide, memberId),
            sendable,
            binding,
            "es-AR",
            null,
            Ct);
        Assert.True(committedWide.IsSuccess);
        Assert.Equal(NowUtc.AddHours(12), Assert.Single(outbox.Options).DiscardAfterUtc);
        outbox.Options.Clear();

        // Caso B: ventana de 24 h de Meta cierra en 1 h (< 12 h de sesión) -> DiscardAfterUtc se recorta a +1 h.
        var flowChatClosing = WhatsAppChat.ForMember(connectedChannel.Id, PhoneNumber.Create("+5491134567890").Value, memberId, NowUtc);
        var verifiedClosing = verifiedWide with { ReplyExpiresAtUtc = NowUtc.AddHours(1) };
        var committedClosing = await flowIssuer.CommitAsync(
            new WhatsAppLockedFormSend(flowChatClosing, verifiedClosing, memberId),
            sendable,
            binding,
            "es-AR",
            null,
            Ct);
        Assert.True(committedClosing.IsSuccess);
        Assert.Equal(NowUtc.AddHours(1), Assert.Single(outbox.Options).DiscardAfterUtc);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(24, false)]
    [InlineData(48, false)]
    public async Task A_queue_slot_cannot_extend_the_original_broadcast_window(int hours, bool fits)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc, TimeSpan.Zero));
        var zones = new TimeZoneService(clock);
        var outbox = new RecordingOutbox();
        var tenantId = Guid.CreateVersion7();
        var tenantContext = new FakeTenantContext { TenantId = tenantId };
        var connectedChannel = WhatsAppChannel.Connect(tenantId, null, "pn-chat", "waba-chat",
            PhoneNumber.Create("+5491130000001").Value, "Atención", false, true, WhatsAppChannelSource.Signup, "UTC", NowUtc);
        var futureSlotUtc = NowUtc.AddHours(hours);
        var customerId = Guid.CreateVersion7();
        var broadcastTemplateId = Guid.CreateVersion7();
        var broadcast = WhatsAppBroadcast.Create(
            "Promo Diciembre",
            broadcastTemplateId,
            "promo",
            [],
            WhatsAppAudienceKind.AllAccepting,
            tag: null,
            scheduledAtUtc: null,
            recipients: 1,
            estimatedCost: new Money(0.1m, CurrencyCode.Create("USD").Value));
        typeof(WhatsAppBroadcast).GetProperty(nameof(WhatsAppBroadcast.TenantId))!.SetValue(broadcast, tenantId);
        Assert.True(broadcast.ConfigureWindow(NowUtc, null, TimeSpan.FromHours(24)).IsSuccess);
        var broadcastRecipient = WhatsAppBroadcastRecipient.Create(
            broadcast.Id,
            customerId,
            PhoneNumber.Create("+5491134567890").Value,
            NowUtc);

        var broadcastChannelRow = new WhatsAppBroadcastChannelRow(
            connectedChannel.Id,
            connectedChannel.PhoneNumberId,
            "+5491130000001",
            WhatsAppNumberStatus.Connected,
            null,
            false,
            [1, 2, 3]);
        var dueReturned = false;
        var broadcastReader = InterfaceStub.Of<IWhatsAppBroadcastReader>(new()
        {
            [nameof(IWhatsAppBroadcastReader.FindNextDueAsync)] = _ =>
            {
                if (dueReturned) return Task.FromResult<WhatsAppDueBroadcast?>(null);
                dueReturned = true;
                return Task.FromResult<WhatsAppDueBroadcast?>(new WhatsAppDueBroadcast(broadcast.Id, broadcastTemplateId, []));
            },
            [nameof(IWhatsAppBroadcastReader.ListSendingChannelsAsync)] = _ =>
                Task.FromResult<IReadOnlyList<WhatsAppBroadcastChannelRow>>([broadcastChannelRow]),
            [nameof(IWhatsAppBroadcastReader.CountContactsSentSinceAsync)] = _ => Task.FromResult(0),
            [nameof(IWhatsAppBroadcastReader.FindQueueWindowAsync)] = _ =>
                Task.FromResult(new WhatsAppBroadcastQueueRow(Coexistence: false, TailAtUtc: futureSlotUtc, TailCount: 0)),
        });
        var broadcastTemplateReader = InterfaceStub.Of<IWhatsAppTemplateReader>(new()
        {
            [nameof(IWhatsAppTemplateReader.FindAsync)] = _ => Task.FromResult<WhatsAppTemplateRow?>(
                new WhatsAppTemplateRow(
                    broadcastTemplateId,
                    "promo",
                    "promo_1",
                    "es-AR",
                    "es_AR",
                    WhatsAppTemplateCategory.Marketing,
                    HasUnsubscribeButton: true,
                    "Promo",
                    [],
                    WhatsAppTemplateStatus.Approved,
                    null,
                    NowUtc,
                    1)),
        });
        var channelAudit = new WhatsAppChannelAuditWriter(
            InterfaceStub.Of<ICurrentUser>([]),
            InterfaceStub.Of<ISecurityEventRepository>([]),
            clock,
            InterfaceStub.Of<IRequestInfo>([]));
        var repository = InterfaceStub.Of<IWhatsAppBroadcastRepository>(new()
        {
            [nameof(IWhatsAppBroadcastRepository.LockDailyLimitAsync)] = _ => Task.CompletedTask,
            [nameof(IWhatsAppBroadcastRepository.GetForUpdateAsync)] = _ => Task.FromResult<WhatsAppBroadcast?>(broadcast),
            [nameof(IWhatsAppBroadcastRepository.ListPendingAsync)] = _ =>
                Task.FromResult<IReadOnlyList<WhatsAppBroadcastRecipient>>([broadcastRecipient]),
        });
        var resolver = new WhatsAppBroadcastChannelResolver(broadcastReader, broadcastTemplateReader, OutboxValidityPolicy.Default, clock);
        var triggers = new WhatsAppBroadcastTriggerIssuer(tenantContext, InterfaceStub.Of<IMessageQueue>([]),
            InterfaceStub.Of<IOrganizationTurnQueue>([]), clock);
        var broadcastDispatch = new WhatsAppBroadcastDispatchService(
            broadcastReader, repository, resolver,
            new WhatsAppBroadcastBudgetResolver(
                InterfaceStub.Of<IWhatsAppTemplateClient>(new()
                {
                    [nameof(IWhatsAppTemplateClient.GetMessagingLimitAsync)] = _ => Task.FromResult(Result.Success<int?>(1000)),
                }),
                InterfaceStub.Of<IWhatsAppTokenProtector>(new()
                {
                    [nameof(IWhatsAppTokenProtector.TryUnprotect)] = _ => "token",
                })),
            new WhatsAppChannelUsageWriter(InterfaceStub.Of<IWhatsAppChannelRepository>([]), channelAudit, triggers, zones, clock),
            new WhatsAppBroadcastQueueWriter(broadcastReader, InterfaceStub.Of<IWhatsAppContactReader>(new()
            {
                [nameof(IWhatsAppContactReader.ListConsentsAsync)] = _ =>
                    Task.FromResult<IReadOnlyDictionary<Guid, WhatsAppConsent>>(
                        new Dictionary<Guid, WhatsAppConsent> { [customerId] = WhatsAppConsent.Accepted }),
            }),
            outbox, new WhatsAppBroadcastSettlementWriter(repository, InterfaceStub.Of<IWhatsAppBroadcastDeliveryReader>([]),
                resolver, triggers, tenantContext, clock), triggers),
            triggers,
            new WhatsAppBroadcastPolicy(EnabledModulePolicy(clock, tenantId), InterfaceStub.Of<ITenantReader>(new()
            {
                [nameof(ITenantReader.FindByIdAsync)] = _ => Task.FromResult<TenantRow?>(
                    new TenantRow(tenantId, TenantKind.Business, TenantStatus.Active, "Prueba")),
            }), tenantContext),
            new FakeUnitOfWork(),
            clock,
            NullLogger<WhatsAppBroadcastDispatchService>.Instance);

        var dispatched = await broadcastDispatch.DispatchNextAsync(Ct);
        Assert.Equal(WhatsAppBroadcastStep.Advanced, dispatched.Value);

        Assert.Equal(!fits, broadcast.WindowFull);
        if (!fits)
        {
            Assert.Empty(outbox.Options);
            Assert.Equal(WhatsAppRecipientStatus.Pending, broadcastRecipient.Status);
            Assert.False(broadcast.IsDue(NowUtc));
            return;
        }
        var broadcastOption = Assert.Single(outbox.Options);
        Assert.Equal(futureSlotUtc, broadcastOption.NotBeforeUtc);
        Assert.Equal(NowUtc.AddHours(24), broadcastOption.DiscardAfterUtc);
    }

    private static WhatsAppModulePolicy EnabledModulePolicy(TimeProvider clock, Guid tenantId) =>
        new(
            InterfaceStub.Of<ITenantFeatureCache>(new()
            {
                [nameof(ITenantFeatureCache.ListAsync)] = _ => Task.FromResult<IReadOnlyList<TenantFeatureRow>>(
                    [new TenantFeatureRow(WhatsAppFeature.Key, true, TenantFeatureSource.Manual, null, 1)]),
            }),
            InterfaceStub.Of<ITenantFeatureReader>(new()
            {
                [nameof(ITenantFeatureReader.ListAsync)] = _ => Task.FromResult<IReadOnlyList<TenantFeatureRow>>(
                    [new TenantFeatureRow(WhatsAppFeature.Key, true, TenantFeatureSource.Manual, null, 1)]),
            }),
            InterfaceStub.Of<IFeatureCatalog>(new()
            {
                ["get_All"] = _ => (IReadOnlyList<FeatureDefinition>)
                    [new FeatureDefinition(WhatsAppFeature.Key, FeatureScope.Both, false)],
            }),
            new FakeTenantContext { TenantId = tenantId },
            clock, InterfaceStub.Of<IFeatureEmergencySwitch>(new() { [nameof(IFeatureEmergencySwitch.IsDisabled)] = _ => false }));

    private sealed class RecordingOutbox : IOutbox
    {
        public List<OutboxEnqueueOptions> Options { get; } = [];
        public List<string> Payloads { get; } = [];

        public Guid Enqueue(string channel, string payload, Guid? userId = null, OutboxEnqueueOptions? options = null)
        {
            Payloads.Add(payload);
            Options.Add(options ?? throw new ArgumentNullException(nameof(options)));
            return Guid.CreateVersion7();
        }

        public Task<IReadOnlySet<Guid>> WithdrawAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class StubTemplateRenderer : IWhatsAppTemplateRenderer
    {
        public ValueTask<WhatsAppOutboundMessage> RenderCodeAsync(string destination, string code, int lifetimeMinutes,
            CultureProfile culture, CancellationToken ct) =>
            ValueTask.FromResult(new WhatsAppOutboundMessage("pn-plat", destination, "codigo_ingreso", "es", [code], code, true));

        public Task<WhatsAppOutboundMessage> RenderInvitationAsync(string destination, InvitationNotice notice, CultureProfile culture, CancellationToken ct) =>
            Task.FromResult(new WhatsAppOutboundMessage("pn-plat", destination, "invitacion_organizacion", "es", []));

        public Task<WhatsAppOutboundMessage?> RenderNoticeAsync(string destination, AccountNotice notice, CultureProfile culture, CancellationToken ct) =>
            Task.FromResult<WhatsAppOutboundMessage?>(new("pn-plat", destination, "aviso_cuenta", "es", []));
    }
}
