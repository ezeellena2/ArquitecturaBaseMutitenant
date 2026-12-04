using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// La configuración de WhatsApp (270 y 272): cada plazo con su mínimo y su máximo, el de la organización hasta el máximo que
/// fija la plataforma, los países sin repetir y habilitados, y el 409 de una versión vieja.
/// </summary>
public sealed class WhatsAppSettingsServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1, true)]
    [InlineData(3650, true)]
    [InlineData(0, false)]
    [InlineData(3651, false)]
    public async Task Organization_retention_goes_from_one_to_the_global_maximum(int days, bool valid)
    {
        using var fixture = new ServiceFixture<WhatsAppSettingsService>(new UpdateWhatsAppOrganizationSettingsRequestValidator());
        var (service, repository, unitOfWork) = Organization(fixture, new Reader());

        var result = await service.UpdateAsync(new(days, 0), Ct);

        Assert.Equal(valid, result.IsSuccess);
        if (valid)
        {
            Assert.Equal(days, repository.Organization!.ChatRetentionDays);
            Assert.True(repository.OrganizationAdded);
            return;
        }
        Assert.Equal("chatRetentionDays", Assert.Single(Assert.IsType<ValidationError>(result.Error).Errors).Key);
        Assert.Equal(0, unitOfWork.Transactions);
    }

    [Fact]
    public async Task Organization_retention_cannot_pass_the_maximum_the_platform_sets()
    {
        using var fixture = new ServiceFixture<WhatsAppSettingsService>(new UpdateWhatsAppOrganizationSettingsRequestValidator());
        var reader = new Reader { Platform = new(["AR"], 90, 30, 4) };
        var (service, repository, unitOfWork) = Organization(fixture, reader);

        var over = await service.UpdateAsync(new(31, 0), Ct);
        var top = await service.UpdateAsync(new(30, 0), Ct);

        // Un error de negocio con su código, bajo el campo, y un texto que dice el máximo de la plataforma.
        var refused = Assert.IsType<ValidationError>(over.Error);
        Assert.Equal(WhatsAppErrors.ChatRetentionOutOfRangeCode, refused.Code);
        var (field, messages) = Assert.Single(refused.Errors);
        Assert.Equal("chatRetentionDays", field);
        Assert.Contains("30", Assert.Single(messages), StringComparison.Ordinal);
        Assert.DoesNotContain("{", messages[0], StringComparison.Ordinal);
        Assert.Equal(1, unitOfWork.Rollbacks);
        Assert.True(top.IsSuccess);
        Assert.Equal(30, repository.Organization!.ChatRetentionDays);
    }

    [Fact]
    public async Task Organization_reads_its_own_retention_trimmed_to_the_platform_maximum()
    {
        using var fixture = new ServiceFixture<WhatsAppSettingsService>(new UpdateWhatsAppOrganizationSettingsRequestValidator());
        var reader = new Reader { Platform = new(["AR"], 90, 30, 4), Organization = new(120, 7) };
        var (service, _, _) = Organization(fixture, reader);

        var trimmed = await service.GetAsync(Ct);
        reader.Organization = null;
        reader.Platform = null;
        var defaults = await service.GetAsync(Ct);

        Assert.Equal((30, 30, 7u), (trimmed.Value.ChatRetentionDays, trimmed.Value.MaxOrganizationChatRetentionDays, trimmed.Value.Version));
        Assert.Equal((WhatsAppSettingsLimits.DefaultChatRetentionDays, WhatsAppSettingsLimits.DefaultMaxOrganizationChatRetentionDays, 0u),
            (defaults.Value.ChatRetentionDays, defaults.Value.MaxOrganizationChatRetentionDays, defaults.Value.Version));
    }

    [Fact]
    public async Task Chat_retention_and_flow_session_hours_are_counts_whose_maximums_come_from_platform_or_defaults()
    {
        var reader = new Reader();
        var contributor = new WhatsAppModuleLimitContributor(reader);
        var resolver = new ModuleLimitResolver([contributor]);

        Assert.Equal(
        [
            new ModuleLimitDefinition("whatsapp.chatRetentionDays", ModuleLimitKind.Count, 90, 1),
            new ModuleLimitDefinition("whatsapp.flowSessionHours", ModuleLimitKind.Count, 24, 1),
        ], contributor.Limits);
        var retentionWithoutRow = await resolver.ResolveAsync("whatsapp.chatRetentionDays", Guid.NewGuid(), Ct);
        var flowWithoutRow = await resolver.ResolveAsync("whatsapp.flowSessionHours", Guid.NewGuid(), Ct);
        reader.Platform = new(["AR"], 120, 30, 4, 12);
        var retentionWithRow = await resolver.ResolveAsync("whatsapp.chatRetentionDays", null, Ct);
        var flowWithRow = await resolver.ResolveAsync("whatsapp.flowSessionHours", null, Ct);

        Assert.Equal((WhatsAppSettingsLimits.DefaultMaxOrganizationChatRetentionDays, 90),
            (retentionWithoutRow.Count, retentionWithoutRow.Effective(null)));
        Assert.Equal((WhatsAppSettingsLimits.DefaultMaxFlowSessionHours, 24),
            (flowWithoutRow.Count, flowWithoutRow.Effective(null)));
        // El plazo de los chats de la plataforma (120) no es el tope de las organizaciones.
        Assert.Equal((30, 30, 20), (retentionWithRow.Count, retentionWithRow.Effective(null), retentionWithRow.Effective(20)));
        Assert.Equal((12, 12, 8, 12), (flowWithRow.Count, flowWithRow.Effective(null), flowWithRow.Effective(8), flowWithRow.Effective(96)));
        await Assert.ThrowsAsync<ArgumentException>(() => contributor.ReadPlatformMaximumAsync("whatsapp.other", Ct));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(168, true)]
    [InlineData(0, false)]
    [InlineData(169, false)]
    public async Task Organization_flow_session_hours_go_from_one_to_global_maximum(int hours, bool valid)
    {
        using var fixture = new ServiceFixture<WhatsAppSettingsService>(new UpdateWhatsAppOrganizationSettingsRequestValidator());
        var (service, repository, unitOfWork) = Organization(fixture, new Reader());

        var result = await service.UpdateAsync(new(90, 0, hours), Ct);

        Assert.Equal(valid, result.IsSuccess);
        if (valid)
        {
            Assert.Equal(hours, repository.Organization!.FlowSessionHours);
            return;
        }
        Assert.Equal("flowSessionHours", Assert.Single(Assert.IsType<ValidationError>(result.Error).Errors).Key);
        Assert.Equal(0, unitOfWork.Transactions);
    }

    [Fact]
    public async Task Organization_flow_session_hours_cannot_pass_platform_maximum_and_lowering_maximum_keeps_saved_value_while_shortening_effective_hours()
    {
        using var fixture = new ServiceFixture<WhatsAppSettingsService>(new UpdateWhatsAppOrganizationSettingsRequestValidator());
        var reader = new Reader { Platform = new(["AR"], 90, 3650, 4, 72) };
        var (service, repository, unitOfWork) = Organization(fixture, reader);

        var over = await service.UpdateAsync(new(90, 0, 80), Ct);
        var top = await service.UpdateAsync(new(90, 0, 72), Ct);

        var refused = Assert.IsType<ValidationError>(over.Error);
        Assert.Equal(WhatsAppErrors.FlowSessionHoursOutOfRangeCode, refused.Code);
        var (field, messages) = Assert.Single(refused.Errors);
        Assert.Equal("flowSessionHours", field);
        Assert.Contains("72", Assert.Single(messages), StringComparison.Ordinal);
        Assert.DoesNotContain("{", messages[0], StringComparison.Ordinal);
        Assert.Equal(1, unitOfWork.Rollbacks);
        Assert.True(top.IsSuccess);
        Assert.Equal(72, repository.Organization!.FlowSessionHours);

        // Decisión 285 y 0060: si la organización guardó 96 y después Plataforma baja el máximo a 48, el GET devuelve 96 y máximo 48,
        // un PUT de una versión anterior sin flowSessionHours conserva 96, y el envío efectivo usa 48.
        reader.Organization = new(90, 5, 96);
        reader.Platform = new(["AR"], 90, 3650, 6, 48);
        var loaded = await service.GetAsync(Ct);
        Assert.Equal((96, 48), (loaded.Value.FlowSessionHours, loaded.Value.MaxFlowSessionHours));

        var resolver = new WhatsAppSettingsResolver(reader, new Channel(),
            new ModuleLimitResolver([new WhatsAppModuleLimitContributor(reader)]), new FakeTenantContext { TenantId = Guid.NewGuid() });
        Assert.Equal(48, await resolver.OrganizationFlowSessionHoursAsync(Ct));

        repository.SetExistingOrganization(repository.Organization!);
        Assert.True((await service.UpdateAsync(new(60, 0, null), Ct)).IsSuccess);
        Assert.Equal((60, 72), (repository.Organization!.ChatRetentionDays, repository.Organization.FlowSessionHours));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(168, true)]
    [InlineData(0, false)]
    [InlineData(169, false)]
    public async Task Platform_max_flow_session_hours_go_from_one_to_168_and_preserve_saved_value_when_omitted(int maxHours, bool valid)
    {
        using var fixture = new ServiceFixture<PlatformWhatsAppSettingsService>(new UpdatePlatformWhatsAppSettingsRequestValidator(new Countries()));
        var reader = new Reader { Platform = new(["AR"], 90, 3650, 2, 72) };
        var (service, repository, unitOfWork) = Platform(fixture, reader);

        var loaded = await service.GetAsync(Ct);
        Assert.Equal(72, loaded.Value.MaxFlowSessionHours);

        var result = await service.UpdateAsync(new(["AR"], 90, 3650, 0, maxHours), Ct);
        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            Assert.Equal("maxFlowSessionHours", Assert.Single(Assert.IsType<ValidationError>(result.Error).Errors).Key);
            Assert.Equal(0, unitOfWork.Transactions);
            return;
        }
        Assert.Equal(maxHours, repository.Platform!.MaxFlowSessionHours);

        // ADR 0060: una versión anterior que omite maxFlowSessionHours conserva lo guardado.
        Assert.True((await service.UpdateAsync(new(["AR"], 60, 365, 0, null), Ct)).IsSuccess);
        Assert.Equal(maxHours, repository.Platform.MaxFlowSessionHours);
    }

    [Fact]
    public async Task Organization_with_an_old_version_is_a_concurrency_conflict()
    {
        using var fixture = new ServiceFixture<WhatsAppSettingsService>(new UpdateWhatsAppOrganizationSettingsRequestValidator());
        var (service, repository, _) = Organization(fixture, new Reader());
        repository.Conflict = true;

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => service.UpdateAsync(new(30, 3), Ct));
        Assert.Equal(3u, repository.ExpectedVersion);
        Assert.Null(repository.Organization);
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(3650, 3650, true)]
    [InlineData(0, 30, false)]
    [InlineData(3651, 30, false)]
    [InlineData(30, 0, false)]
    [InlineData(30, 3651, false)]
    public async Task Platform_retentions_go_from_one_to_ten_years(int chats, int organizationMaximum, bool valid)
    {
        using var fixture = new ServiceFixture<PlatformWhatsAppSettingsService>(new UpdatePlatformWhatsAppSettingsRequestValidator(new Countries()));
        var (service, repository, unitOfWork) = Platform(fixture, new Reader());

        var result = await service.UpdateAsync(new(["AR"], chats, organizationMaximum, 0), Ct);

        Assert.Equal(valid, result.IsSuccess);
        if (valid)
        {
            Assert.Equal((chats, organizationMaximum), (repository.Platform!.ChatRetentionDays, repository.Platform.MaxOrganizationChatRetentionDays));
            return;
        }
        var field = chats is < 1 or > 3650 ? "chatRetentionDays" : "maxOrganizationChatRetentionDays";
        Assert.Equal(field, Assert.Single(Assert.IsType<ValidationError>(result.Error).Errors).Key);
        Assert.Equal(0, unitOfWork.Transactions);
    }

    [Theory]
    [InlineData("AR,AR")]
    [InlineData("AR,BR")]
    [InlineData("ZZ")]
    [InlineData("ar")]
    [InlineData("")]
    public async Task Platform_countries_are_enabled_and_not_repeated(string list)
    {
        var countries = list.Split(',', StringSplitOptions.RemoveEmptyEntries);
        using var fixture = new ServiceFixture<PlatformWhatsAppSettingsService>(new UpdatePlatformWhatsAppSettingsRequestValidator(new Countries()));
        var (service, repository, unitOfWork) = Platform(fixture, new Reader());

        var result = await service.UpdateAsync(new(countries, 90, 3650, 0), Ct);

        Assert.Equal("allowedCountries", Assert.Single(Assert.IsType<ValidationError>(result.Error).Errors).Key);
        Assert.Equal(0, unitOfWork.Transactions);
        Assert.Null(repository.Platform);
    }

    [Fact]
    public async Task Platform_saves_the_countries_once_ordered_and_reads_the_configured_ones_without_a_row()
    {
        using var fixture = new ServiceFixture<PlatformWhatsAppSettingsService>(new UpdatePlatformWhatsAppSettingsRequestValidator(new Countries()));
        var events = new Events();
        var (service, repository, _) = Platform(fixture, new Reader(), events);

        var before = await service.GetAsync(Ct);
        var saved = await service.UpdateAsync(new(["UY", "AR"], 60, 365, 0), Ct);

        // Es global: el guardado deja su evento de seguridad en la misma transacción, sin organización.
        var recorded = Assert.Single(events.Items);
        Assert.Equal((SecurityEventType.PlatformSettingsChanged, (Guid?)null), (recorded.Type, recorded.TargetTenantId));

        Assert.Equal(["AR"], before.Value.AllowedCountries);
        Assert.Equal(0u, before.Value.Version);
        Assert.True(saved.IsSuccess);
        Assert.True(repository.PlatformAdded);
        Assert.Equal(["AR", "UY"], repository.Platform!.AllowedCountries);
    }

    [Fact]
    public async Task Platform_countries_require_at_least_one_country_with_Meta_rates()
    {
        using var fixture = new ServiceFixture<PlatformWhatsAppSettingsService>(new UpdatePlatformWhatsAppSettingsRequestValidator(new Countries()));
        var events = new Events();
        var (service, repository, unitOfWork) = Platform(fixture, new Reader(), events);

        var withoutRates = await service.UpdateAsync(new(["UY"], 90, 3650, 0), Ct);
        var severalWithoutRates = await service.UpdateAsync(new(["AD", "UY"], 90, 3650, 0), Ct);

        foreach (var rejected in new[] { withoutRates, severalWithoutRates })
        {
            Assert.True(rejected.IsFailure);
            var validation = Assert.IsType<ValidationError>(rejected.Error);
            Assert.Equal(WhatsAppErrors.CountriesWithoutRatesCode, validation.Code);
            Assert.Equal("allowedCountries", Assert.Single(validation.Errors).Key);
        }
        Assert.Equal(2, unitOfWork.Rollbacks);
        Assert.Null(repository.Platform);
        Assert.Empty(events.Items);

        // Si algún país habilitado tiene tarifas (aunque otro sin tarifa quede primero al ordenar), se puede guardar.
        var withCoveredCountry = await service.UpdateAsync(new(["AD", "AR"], 90, 3650, 0), Ct);
        Assert.True(withCoveredCountry.IsSuccess);
        Assert.Equal(["AD", "AR"], repository.Platform!.AllowedCountries);
    }

    [Fact]
    public async Task Platform_with_an_old_version_is_a_concurrency_conflict()
    {
        using var fixture = new ServiceFixture<PlatformWhatsAppSettingsService>(new UpdatePlatformWhatsAppSettingsRequestValidator(new Countries()));
        var (service, repository, _) = Platform(fixture, new Reader());
        repository.Conflict = true;

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => service.UpdateAsync(new(["AR"], 90, 3650, 5), Ct));
        Assert.Equal(5u, repository.ExpectedVersion);
        Assert.Null(repository.Platform);
    }

    private static (WhatsAppSettingsService, Repository, FakeUnitOfWork) Organization(
        ServiceFixture<WhatsAppSettingsService> fixture, Reader reader)
    {
        var repository = new Repository();
        var unitOfWork = new FakeUnitOfWork();
        var resolver = new WhatsAppSettingsResolver(reader, new Channel(),
            new ModuleLimitResolver([new WhatsAppModuleLimitContributor(reader)]), new FakeTenantContext { TenantId = Guid.NewGuid() });
        return (new WhatsAppSettingsService(reader, repository, resolver, unitOfWork,
            fixture.Validator, new JsonReferenceDataCatalog(), fixture.TimeProvider, fixture.Logger), repository, unitOfWork);
    }

    private static (PlatformWhatsAppSettingsService, Repository, FakeUnitOfWork) Platform(
        ServiceFixture<PlatformWhatsAppSettingsService> fixture, Reader reader, Events? events = null, Rates? rates = null)
    {
        var repository = new Repository();
        var unitOfWork = new FakeUnitOfWork();
        var audit = new PlatformWhatsAppAuditWriter(new Operator(), events ?? new Events(), new Request(), fixture.TimeProvider);
        return (new PlatformWhatsAppSettingsService(repository, new WhatsAppSettingsResolver(reader, new Channel(), null!, null!), audit,
            rates ?? new Rates("AR"), unitOfWork, fixture.Validator, fixture.TimeProvider, fixture.Logger), repository, unitOfWork);
    }

    private sealed class Rates(params string[] countries) : IWhatsAppRateReader
    {
        private static readonly Money Sample = new(0.0618m, CurrencyCode.Create("USD").Value);

        public Task<Money?> FindAsync(string countryCode, WhatsAppPricingCategory category, DateOnly date, CancellationToken ct) =>
            Task.FromResult<Money?>(countries.Contains(countryCode, StringComparer.Ordinal) ? Sample : null);

        public Task<(string CountryCode, Money Price)?> FindFallbackAsync(WhatsAppPricingCategory category, DateOnly date, CancellationToken ct) =>
            Task.FromResult(countries.Order(StringComparer.Ordinal).Select(code => ((string CountryCode, Money Price)?)(code, Sample)).FirstOrDefault());
    }

    private sealed class Events : ISecurityEventRepository
    {
        public List<SecurityEvent> Items { get; } = [];
        public void Add(SecurityEvent securityEvent) => Items.Add(securityEvent);
    }

    private sealed class Operator : ICurrentUser
    {
        public Guid? UserId { get; } = Guid.NewGuid();
        public Access? Access => Domain.Users.Access.Platform;
    }

    private sealed class Request : IRequestInfo
    {
        public string? IpAddress => "203.0.113.27";
        public string? UserAgent => null;
    }

    private sealed class Reader : IWhatsAppSettingsReader
    {
        public WhatsAppPlatformSettingsRow? Platform { get; set; }
        public WhatsAppOrganizationSettingsRow? Organization { get; set; }

        public Task<WhatsAppPlatformSettingsRow?> FindPlatformAsync(CancellationToken ct) => Task.FromResult(Platform);

        public Task<WhatsAppOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct) => Task.FromResult(Organization);
    }

    private sealed class Repository : IWhatsAppSettingsRepository
    {
        public bool Conflict { get; set; }
        public uint? ExpectedVersion { get; private set; }
        public WhatsAppPlatformSettings? Platform { get; private set; }
        public WhatsAppOrganizationSettings? Organization { get; private set; }
        public bool PlatformAdded { get; private set; }
        public bool OrganizationAdded { get; private set; }

        public Task<WhatsAppPlatformSettings?> GetPlatformForUpdateAsync(uint expectedVersion, CancellationToken ct)
        {
            ExpectedVersion = expectedVersion;
            return Conflict ? throw new ConcurrencyConflictException() : Task.FromResult(Platform);
        }

        public Task<WhatsAppOrganizationSettings?> GetOrganizationForUpdateAsync(uint expectedVersion, CancellationToken ct)
        {
            ExpectedVersion = expectedVersion;
            return Conflict ? throw new ConcurrencyConflictException() : Task.FromResult(Organization);
        }

        public void Add(WhatsAppPlatformSettings settings) => (Platform, PlatformAdded) = (settings, true);
        public void Add(WhatsAppOrganizationSettings settings) => (Organization, OrganizationAdded) = (settings, true);
        public void MarkUpdated(WhatsAppPlatformSettings settings) => Platform = settings;
        public void MarkUpdated(WhatsAppOrganizationSettings settings) => Organization = settings;
        public void SetExistingOrganization(WhatsAppOrganizationSettings settings) => (Organization, OrganizationAdded) = (settings, false);
    }

    /// <summary>Andorra, Argentina y Uruguay habilitados; Brasil, en el catálogo pero apagado.</summary>
    private sealed class Countries : ICountryCatalog
    {
        private static readonly CountryCatalogEntry[] Rows =
            [Country("AD", true), Country("AR", true), Country("UY", true), Country("BR", false)];

        public Task<IReadOnlyList<CountryCatalogEntry>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CountryCatalogEntry>>(Rows);

        public Task<CountryCatalogEntry?> FindAsync(string code, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(row => row.Code == code));

        private static CountryCatalogEntry Country(string code, bool enabled) =>
            new(code, code + "X", "000", null, null, null, enabled, null, []);
    }

    /// <summary>Solo los países de arranque: el respaldo mientras Plataforma no guarda los suyos.</summary>
    private sealed class Channel : IWhatsAppChannelSettings
    {
        public bool IsEnabled => true;
        public string? PhoneNumberId => null;
        public string? ContactPhone => null;
        public IReadOnlyList<string> ConfiguredCountries => ["AR"];
        public int DailyAuthCodeLimit => 100;
        public Result ValidateNewDestination(LoginCodeDestination destination, IReadOnlyList<string> allowedCountries) =>
            Result.Success();
    }
}
