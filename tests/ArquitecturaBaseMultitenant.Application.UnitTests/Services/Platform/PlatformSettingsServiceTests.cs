using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Settings;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Application.Validation.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using System.Text.Json;
using System.Globalization;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Platform;

public sealed class PlatformSettingsServiceTests
{
    private const string Sales = "ventas@example.com";
    private const string Support = "soporte@example.com";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Module_terms_share_the_revision_and_audit_and_survive_an_older_client()
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var repository = new StubRepository();
        var settings = repository.Settings!;
        var audit = new StubEvents();
        var transaction = new FakeUnitOfWork();
        var service = Create(fixture, repository, audit, transaction);
        var request = new UpdatePlatformSettingsRequest(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1,
            Sales, Support, settings.Version, "Plazos de módulos");

        Assert.Equal((14, 30), (settings.ModuleTrialDays, settings.ModulePriceNoticeDays));
        Assert.True((await service.UpdateAsync(request, 1, 90, Ct)).IsSuccess);
        Assert.Equal(1, transaction.Transactions);
        Assert.Equal(settings.Version, repository.ExpectedVersion);
        Assert.True(repository.Marked);
        var entry = Assert.Single(audit.Items);
        Assert.Equal(SecurityEventType.PlatformSettingsChanged, entry.Type);
        Assert.Equal(request.Reason, entry.Reason);
        using var changes = JsonDocument.Parse(entry.Changes);
        var trial = changes.RootElement.GetProperty("moduleTrialDays");
        var notice = changes.RootElement.GetProperty("modulePriceNoticeDays");
        Assert.Equal(14, trial.GetProperty("before").GetInt32());
        Assert.Equal(1, trial.GetProperty("after").GetInt32());
        Assert.Equal(30, notice.GetProperty("before").GetInt32());
        Assert.Equal(90, notice.GetProperty("after").GetInt32());
        Assert.True((await service.UpdateAsync(request with { MaxOwnedOrganizations = 2 }, Ct)).IsSuccess);
        Assert.Equal((1, 90), (settings.ModuleTrialDays, settings.ModulePriceNoticeDays));
        Assert.True((await service.UpdateAsync(request, 90, null, Ct)).IsSuccess);
        Assert.Equal((90, 90), (settings.ModuleTrialDays, settings.ModulePriceNoticeDays));
    }

    [Theory]
    [InlineData(0, 60, 0)]
    [InlineData(91, 60, 0)]
    [InlineData(20, 0, 0)]
    [InlineData(20, 91, 0)]
    [InlineData(20, 1, 7)]
    public async Task Module_terms_reject_invalid_or_stale_updates_atomically(int trial, int notice, int revision)
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var repository = new StubRepository();
        var audit = new StubEvents();
        var service = Create(fixture, repository, audit, new FakeUnitOfWork());
        var result = await service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Open, 2,
            Sales, Support, (uint)revision, "Cambio"), trial, notice, Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(revision > 0 ? Domain.Common.RequestErrors.ConcurrencyConflict : SettingsErrors.InvalidPlatformConfiguration, result.Error);
        var settings = repository.Settings!;
        Assert.Equal((14, 30, 1), (settings.ModuleTrialDays, settings.ModulePriceNoticeDays, settings.MaxOwnedOrganizations));
        Assert.False(repository.Marked);
        Assert.Empty(audit.Items);
    }

    [Fact]
    public async Task Update_commits_settings_and_operator_event_in_one_transaction()
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var events = new List<string>();
        var repository = new StubRepository();
        var audit = new StubEvents();
        var unitOfWork = new FakeUnitOfWork(events);
        var service = Create(fixture, repository, audit, unitOfWork);

        var result = await service.UpdateAsync(new(ConsumerSignupMode.Closed, BusinessSignupMode.RequiresApproval, 3, Sales, Support, 7, "Control del alta"), Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(7u, repository.ExpectedVersion);
        Assert.Equal(ConsumerSignupMode.Closed, repository.Settings!.ConsumerSignup);
        Assert.True(repository.Marked);
        Assert.Equal(new[] { "commit" }, events);
        Assert.Equal(1, unitOfWork.Transactions);
        var securityEvent = Assert.Single(audit.Items);
        Assert.Equal(SecurityEventType.PlatformSettingsChanged, securityEvent.Type);
        Assert.Equal(AuditActorKind.PlatformOperator, securityEvent.ActorKind);
        Assert.Equal("Control del alta", securityEvent.Reason);
        Assert.Equal(fixture.TimeProvider.GetUtcNow().UtcDateTime, securityEvent.OccurredAtUtc);
        Assert.Equal("203.0.113.*", securityEvent.MaskedIpAddress);
        using var changes = JsonDocument.Parse(securityEvent.Changes);
        Assert.Equal(5, changes.RootElement.EnumerateObject().Count());
        // Los correos de contacto quedan como «cambió», sin el valor.
        Assert.True(changes.RootElement.GetProperty("salesEmailChanged").GetProperty("after").GetBoolean());
        Assert.True(changes.RootElement.GetProperty("supportEmailChanged").GetProperty("after").GetBoolean());
        Assert.DoesNotContain("example.com", securityEvent.Changes);
        Assert.Equal(Email.Create(Support).Value, repository.Settings.SupportEmail);
        Assert.Equal("Open", changes.RootElement.GetProperty("consumerSignup").GetProperty("before").GetString());
        Assert.Equal("Closed", changes.RootElement.GetProperty("consumerSignup").GetProperty("after").GetString());
        Assert.Equal(1, changes.RootElement.GetProperty("maxOwnedOrganizations").GetProperty("before").GetInt32());
        Assert.Equal(3, changes.RootElement.GetProperty("maxOwnedOrganizations").GetProperty("after").GetInt32());
        Assert.DoesNotContain("Control del alta", securityEvent.Changes);
    }

    [Theory]
    [InlineData(0, "Motivo")]
    [InlineData(3, " ")]
    public async Task Invalid_input_never_opens_a_transaction(int limit, string reason)
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var unitOfWork = new FakeUnitOfWork();
        var audit = new StubEvents();
        var service = Create(fixture, new StubRepository(), audit, unitOfWork);

        Assert.True((await service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Open, limit, Sales, Support, 1, reason), Ct)).IsFailure);
        Assert.Equal(0, unitOfWork.Transactions);
        Assert.Empty(audit.Items);
    }

    [Fact]
    public async Task Invalid_contact_emails_and_other_fields_are_reported_together_without_a_transaction()
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var unitOfWork = new FakeUnitOfWork();
        var audit = new StubEvents();
        var service = Create(fixture, new StubRepository(), audit, unitOfWork);

        var result = await service.UpdateAsync(
            new(ConsumerSignupMode.Open, BusinessSignupMode.Open, 0, "no-es-un-correo", "", 1, " "), Ct);

        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal([ValidationTexts.EmailInvalid], error.Errors["salesEmail"]);
        Assert.Equal([ValidationTexts.EmailInvalid], error.Errors["supportEmail"]);
        Assert.True(error.Errors.ContainsKey("maxOwnedOrganizations"));
        Assert.True(error.Errors.ContainsKey("reason"));
        Assert.Equal(0, unitOfWork.Transactions);
        Assert.Empty(audit.Items);
    }

    [Theory]
    [InlineData(0, "es-AR", "Usá un número de 1 a 50.")]
    [InlineData(51, "es-AR", "Usá un número de 1 a 50.")]
    [InlineData(0, "en-US", "Use a number from 1 to 50.")]
    [InlineData(51, "en-US", "Use a number from 1 to 50.")]
    public async Task Owned_organization_limits_outside_the_range_are_localized_without_side_effects(
        int limit, string culture, string message)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
            var events = new List<string>();
            var repository = new StubRepository();
            var audit = new StubEvents();
            var unitOfWork = new FakeUnitOfWork(events);
            var service = Create(fixture, repository, audit, unitOfWork);

            var result = await service.UpdateAsync(new(ConsumerSignupMode.Closed, BusinessSignupMode.Closed,
                limit, Sales, Support, 7, "Cambio del límite"), Ct);

            Assert.True(result.IsFailure);
            var error = Assert.IsType<ValidationError>(result.Error);
            Assert.Equal("maxOwnedOrganizations", Assert.Single(error.Errors).Key);
            Assert.Equal(message, Assert.Single(error.Errors["maxOwnedOrganizations"]));
            Assert.Equal(0, unitOfWork.Transactions);
            Assert.False(repository.Marked);
            Assert.Null(repository.ExpectedVersion);
            Assert.Equal(ConsumerSignupMode.Open, repository.Settings!.ConsumerSignup);
            Assert.Equal(BusinessSignupMode.Open, repository.Settings.BusinessSignup);
            Assert.Equal(1, repository.Settings.MaxOwnedOrganizations);
            Assert.Null(repository.Settings.SalesEmail);
            Assert.Null(repository.Settings.SupportEmail);
            Assert.Empty(audit.Items);
            Assert.Empty(events);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(50)]
    public async Task Inclusive_owned_organization_bounds_commit(int limit)
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var events = new List<string>();
        var repository = new StubRepository();
        var audit = new StubEvents();
        var unitOfWork = new FakeUnitOfWork(events);
        var service = Create(fixture, repository, audit, unitOfWork);

        var result = await service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Open,
            limit, Sales, Support, 7, "Cambio del límite"), Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(limit, repository.Settings!.MaxOwnedOrganizations);
        Assert.True(repository.Marked);
        Assert.Equal(7u, repository.ExpectedVersion);
        Assert.Equal(1, unitOfWork.Transactions);
        Assert.Equal(1, unitOfWork.Commits);
        Assert.Single(audit.Items);
        Assert.Equal(new[] { "commit" }, events);
    }

    [Fact]
    public async Task A_commit_conflict_is_not_hidden()
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var unitOfWork = new FakeUnitOfWork { CommitFailure = new ConcurrencyConflictException() };
        var service = Create(fixture, new StubRepository(), new StubEvents(), unitOfWork);

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Closed, 2, Sales, Support, 1, "Cambio"), Ct));
    }

    [Fact]
    public async Task Reading_names_the_sender_address_of_the_installation_next_to_the_saved_names()
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var service = new PlatformSettingsService(new StubReader(new PlatformSettingsRow(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1, 30,
                SenderName: "Equipo de Delta Apps")), new StubRepository(), new FakeUnitOfWork(), fixture.Validator,
            new PlatformSettingsAuditWriter(new StubUser(), new StubEvents(), fixture.TimeProvider, new StubRequest()), new StubBranding(),
            [], fixture.TimeProvider, fixture.Logger);

        var settings = (await service.GetAsync(Ct)).Value;

        // «Así llega» dice el «De» completo: el nombre guardado y la dirección que fija la instalación, que no se edita.
        Assert.Equal(("Arquitectura Base", "Equipo de Delta Apps", "no-responder@example.test"),
            (settings.AppName, settings.SenderName, settings.SenderAddress));
    }

    [Fact]
    public async Task Retention_and_mail_rules_are_saved_and_kept_when_omitted()
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var repository = new StubRepository();
        var audit = new StubEvents();
        var service = Create(fixture, repository, audit, new FakeUnitOfWork());

        Assert.True((await service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1, Sales, Support, 1,
            "Plazos y correos")
        {
            LoginAuditRetentionMonths = 120,
            LoginCodeRetentionDays = 1,
            ClosedInvitationRetentionDays = 7,
            IntegrationFeedbackRetentionDays = 45,
            AppName = " Mi App ",
            SenderName = "Equipo",
            EmailLogoUrl = "https://cdn.example.test/logo.png",
        }, Ct)).IsSuccess);

        var saved = repository.Settings!;
        Assert.Equal(new IdentityRetentionPeriods(120, 1, 7), saved.RetentionPeriods);
        Assert.Equal(45, saved.IntegrationFeedbackRetentionDays);
        Assert.Equal(("Mi App", "Equipo", "https://cdn.example.test/logo.png"), (saved.AppName, saved.SenderName, saved.EmailLogoUrl));
        using (var changes = JsonDocument.Parse(audit.Items[^1].Changes))
        {
            Assert.Equal(12, changes.RootElement.GetProperty("loginAuditRetentionMonths").GetProperty("before").GetInt32());
            Assert.Equal(120, changes.RootElement.GetProperty("loginAuditRetentionMonths").GetProperty("after").GetInt32());
            var feedback = changes.RootElement.GetProperty("integrationFeedbackRetentionDays");
            Assert.Equal(90, feedback.GetProperty("before").GetInt32());
            Assert.Equal(45, feedback.GetProperty("after").GetInt32());
            Assert.True(changes.RootElement.TryGetProperty("appNameChanged", out _));
        }

        Assert.True((await service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1, Sales, Support, 2,
            "Sin cambios de reglas")
        { EmailLogoUrl = "" }, Ct)).IsSuccess);

        Assert.Equal(new IdentityRetentionPeriods(120, 1, 7), saved.RetentionPeriods);
        Assert.Equal(45, saved.IntegrationFeedbackRetentionDays);
        // El logo quitado queda vacío, no null: así no vuelve el de arranque (Email:LogoUrl).
        Assert.Equal(("Mi App", "Equipo", string.Empty), (saved.AppName, saved.SenderName, saved.EmailLogoUrl));
    }

    [Theory]
    [InlineData(0, 30, 30)]
    [InlineData(121, 30, 30)]
    [InlineData(12, 0, 30)]
    [InlineData(12, 3651, 30)]
    [InlineData(12, 30, 6)]
    [InlineData(12, 30, 3651)]
    public async Task Retention_outside_its_bounds_fails_without_a_transaction(int months, int codeDays, int invitationDays)
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var unitOfWork = new FakeUnitOfWork();
        var service = Create(fixture, new StubRepository(), new StubEvents(), unitOfWork);

        var result = await service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1, Sales, Support, 1,
            "Fuera de rango")
        {
            LoginAuditRetentionMonths = months,
            LoginCodeRetentionDays = codeDays,
            ClosedInvitationRetentionDays = invitationDays,
        }, Ct);

        Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(0, unitOfWork.Transactions);
    }

    [Fact]
    public async Task Rate_limits_are_kept_when_omitted_and_replaced_whole_when_sent()
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var repository = new StubRepository();
        var audit = new StubEvents();
        var service = Create(fixture, repository, audit, new FakeUnitOfWork());

        Assert.True((await service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1, Sales, Support, 1,
            "Sin cuotas"), Ct)).IsSuccess);
        Assert.Equal(PlatformRateLimits.Initial, repository.Settings!.RateLimits);
        Assert.DoesNotContain("rateLimits", audit.Items[^1].Changes, StringComparison.Ordinal);

        var edited = PlatformRateLimits.Initial with { Ip = new(450, 30) };
        Assert.True((await service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1, Sales, Support, 2,
            "Más pedidos por IP", Input(edited)), Ct)).IsSuccess);

        Assert.Equal(edited, repository.Settings.RateLimits);
        using var changes = JsonDocument.Parse(audit.Items[^1].Changes);
        Assert.Equal(["rateLimits.ip.permitLimit", "rateLimits.ip.windowSeconds"], changes.RootElement.EnumerateObject()
            .Select(change => change.Name).Where(name => name.StartsWith("rateLimits.", StringComparison.Ordinal)));
        Assert.Equal(300, changes.RootElement.GetProperty("rateLimits.ip.permitLimit").GetProperty("before").GetInt32());
        Assert.Equal(450, changes.RootElement.GetProperty("rateLimits.ip.permitLimit").GetProperty("after").GetInt32());
        Assert.Equal(30, changes.RootElement.GetProperty("rateLimits.ip.windowSeconds").GetProperty("after").GetInt32());
    }

    [Theory]
    [InlineData(0, 60, "permitLimit", "Usá un número de 1 a 1.000.000.")]
    [InlineData(1_000_001, 60, "permitLimit", "Usá un número de 1 a 1.000.000.")]
    [InlineData(10, 0, "windowSeconds", "Usá de 1 a 86.400 segundos.")]
    [InlineData(10, 86_401, "windowSeconds", "Usá de 1 a 86.400 segundos.")]
    public async Task Rate_limits_outside_their_bounds_fail_by_field_without_a_transaction(int permitLimit,
        int windowSeconds, string field, string message)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("es-AR");
            using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
            var unitOfWork = new FakeUnitOfWork();
            var service = Create(fixture, new StubRepository(), new StubEvents(), unitOfWork);

            var result = await service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1, Sales, Support, 1,
                "Cuotas", Input(PlatformRateLimits.Initial with { WhatsAppWebhook = new(permitLimit, windowSeconds) })), Ct);

            var error = Assert.IsType<ValidationError>(result.Error);
            Assert.Equal(message, Assert.Single(error.Errors["rateLimits.whatsAppWebhook." + field]));
            Assert.Single(error.Errors);
            Assert.Equal(0, unitOfWork.Transactions);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Fact]
    public async Task Sent_rate_limits_need_the_twelve_profiles()
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var unitOfWork = new FakeUnitOfWork();
        var service = Create(fixture, new StubRepository(), new StubEvents(), unitOfWork);

        var result = await service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1, Sales, Support, 1,
            "Cuotas", Input(PlatformRateLimits.Initial) with { PublicIp = null, AssistantNewKey = new(3, null) }), Ct);

        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(["rateLimits.assistantNewKey.windowSeconds", "rateLimits.publicIp"], error.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(0, unitOfWork.Transactions);
    }

    private static PlatformRateLimitsInput Input(PlatformRateLimits limits) => new(Quota(limits.Ip), Quota(limits.PublicIp),
        Quota(limits.Identity), Quota(limits.Tenant), Quota(limits.LoginCode), Quota(limits.LoginVerify),
        Quota(limits.InvitationPreview), Quota(limits.InvitationAccept), Quota(limits.AssistantQuickQuery),
        Quota(limits.AssistantConversation), Quota(limits.AssistantNewKey), Quota(limits.WhatsAppWebhook));

    private static RateLimitQuotaInput Quota(RateLimitQuota quota) => new(quota.PermitLimit, quota.WindowSeconds);

    /// <summary>Una difusión en curso ya programó su cierre con la vigencia anterior: solo hace falta avisar si se acorta.</summary>
    [Theory]
    [InlineData(23, 1)]
    [InlineData(24, 0)]
    [InlineData(48, 0)]
    public async Task Only_a_shorter_validity_of_the_broadcasts_is_announced_in_the_same_commit(int hours, int announced)
    {
        using var fixture = new ServiceFixture<PlatformSettingsService>(new UpdatePlatformSettingsRequestValidator());
        var observer = new StubValidityObserver();
        var unitOfWork = new FakeUnitOfWork();
        var service = Create(fixture, new StubRepository(), new StubEvents(), unitOfWork, observer);

        Assert.True((await service.UpdateAsync(new(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1, Sales, Support, 1, "Vigencias")
        {
            OutboxValidity = new OutboxValidityInput(60, 24, hours, 24, 72),
        }, Ct)).IsSuccess);

        Assert.Equal(Enumerable.Repeat(OutboxValidityCategory.Broadcasts, announced), observer.Shortened);
    }

    private static PlatformSettingsService Create(ServiceFixture<PlatformSettingsService> fixture, StubRepository repository,
        StubEvents events, FakeUnitOfWork unitOfWork, params IOutboxValidityObserver[] observers) =>
        new(new StubReader(), repository, unitOfWork, fixture.Validator,
            new PlatformSettingsAuditWriter(new StubUser(), events, fixture.TimeProvider, new StubRequest()), new StubBranding(), observers,
            fixture.TimeProvider, fixture.Logger);

    private sealed class StubValidityObserver : IOutboxValidityObserver
    {
        public List<OutboxValidityCategory> Shortened { get; } = [];

        public Task OnValidityShortenedAsync(OutboxValidityCategory category, CancellationToken cancellationToken)
        {
            Shortened.Add(category);
            return Task.CompletedTask;
        }
    }

    private sealed class StubBranding : IEmailBrandingDefaults
    {
        public string AppName => "Arquitectura Base";

        public string SenderName => "Arquitectura Base";

        public string? LogoUrl => null;

        public string? SenderAddress => "no-responder@example.test";
    }

    private sealed class StubReader(PlatformSettingsRow? row = null) : IPlatformSettingsReader
    {
        public Task<PlatformSettingsRow?> FindAsync(CancellationToken ct) => Task.FromResult(row);

        public Task<PlatformRateLimits?> FindRateLimitsAsync(CancellationToken ct) => Task.FromResult<PlatformRateLimits?>(null);

        public Task<IdentityRetentionPeriods> FindRetentionPeriodsAsync(CancellationToken ct) =>
            Task.FromResult(IdentityRetentionPeriods.Default);

        public Task<OutboxValidityResponse> FindOutboxValidityAsync(CancellationToken ct) =>
            Task.FromResult(row?.OutboxValidity ?? OutboxValidityResponse.Default);

        public Task<PlatformBrandingRow> FindBrandingAsync(CancellationToken ct) => Task.FromResult(new PlatformBrandingRow("Arquitectura Base", "Arquitectura Base", null));
    }

    private sealed class StubRepository : IPlatformSettingsRepository
    {
        public PlatformSettings? Settings { get; } = PlatformSettings.Create(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1);
        public uint? ExpectedVersion { get; private set; }
        public bool Marked { get; private set; }
        public Task<PlatformSettings?> GetAsync(CancellationToken ct) => Task.FromResult(Settings);
        public Task<PlatformSettings?> GetForUpdateAsync(uint version, CancellationToken ct) { ExpectedVersion = version; return Task.FromResult(Settings); }
        public void MarkUpdated(PlatformSettings settings) => Marked = true;
        public void Add(PlatformSettings settings) => throw new NotSupportedException();
    }

    private sealed class StubUser : ICurrentUser
    {
        public Guid? UserId { get; } = Guid.CreateVersion7();
        public Access? Access => Domain.Users.Access.Platform;
    }

    private sealed class StubRequest : IRequestInfo
    {
        public string? IpAddress => "203.0.113.27";
        public string? UserAgent => null;
    }

    private sealed class StubEvents : ISecurityEventRepository
    {
        public List<SecurityEvent> Items { get; } = [];
        public void Add(SecurityEvent item) => Items.Add(item);
    }
}
