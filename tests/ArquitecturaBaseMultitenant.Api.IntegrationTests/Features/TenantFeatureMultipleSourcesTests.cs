using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Features;

/// <summary>
/// Una fila por origen (ADR 0069). Cualquier vía vigente habilita el módulo en <c>[FeatureGate]</c>, en <c>/api/me</c>
/// y en la política de WhatsApp sin sesión. La ficha distingue la fila de Plataforma de la aprobada y valida ambas
/// versiones cuando al apagar o fijar una fecha también termina la aprobación.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class TenantFeatureMultipleSourcesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Any_current_row_of_the_organization_turns_the_module_on()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await isolated.Services.SeedDatabaseAsync(Ct);
        var clock = new FakeTimeProvider(isolated.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        using var host = isolated.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("FeatureManagement:test-business:EnabledFor:0:Name", "Tenant");
            builder.UseSetting("FeatureManagement:test-consumer:EnabledFor:0:Name", "Tenant");
            builder.UseSetting("FeatureManagement:test-emergency:EnabledFor:0:Name", "Tenant");
            builder.UseSetting("FeatureManagement:test-emergency", "false");
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new TestFeatureCatalog()));
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
            });
        });
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(isolated, client, Ct);
        await SampleAccountsFixture.SeedAsync(host.Services, account.Email.Value, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct);
        using var initialMe = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct);
        var businessId = initialMe!.RootElement.GetProperty("activeTenantId").GetGuid();
        var otherId = await CreateBusinessAsync(host.Services, "Otra organización de módulos");
        var nowUtc = clock.GetUtcNow().UtcDateTime;

        // La fila vigente de otra organización no prende nada en esta.
        await AddAsync(host.Services, otherId, "test-business", true, TenantFeatureSource.Subscription, null);
        await AddAsync(host.Services, otherId, "test-business", true, TenantFeatureSource.Approved, null);
        await AssertBusinessModuleAsync(client, false);

        // Con filas, ninguna vigente: apagado. Una aprobada vigente al lado de una manual apagada lo prende.
        await AddAsync(host.Services, businessId, "test-business", false, TenantFeatureSource.Manual, null);
        await AssertBusinessModuleAsync(client, false);
        await AddAsync(host.Services, businessId, "test-business", true, TenantFeatureSource.Approved, nowUtc.AddMinutes(1));
        await AssertBusinessModuleAsync(client, true);

        // La aprobada vence en su instante aunque las filas sigan en la caché; una suscripción vigente lo vuelve a prender.
        clock.Advance(TimeSpan.FromMinutes(1));
        await AssertBusinessModuleAsync(client, false);
        await AddAsync(host.Services, businessId, "test-business", true, TenantFeatureSource.Subscription, null);
        await AssertBusinessModuleAsync(client, true);

        // El apagado de emergencia sigue mandando sobre cualquier fila vigente.
        await AddAsync(host.Services, businessId, "test-emergency", true, TenantFeatureSource.Subscription, null);
        using var emergency = await client.GetAsync("/test/features/emergency", Ct);
        Assert.Equal(HttpStatusCode.NotFound, emergency.StatusCode);

        // Consumer no ve un módulo Business aunque su espacio tenga una fila vigente.
        await AccountJourney.AuthorizeAsync(client, "consumer", Ct);
        using var consumerMe = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct);
        var personalId = consumerMe!.RootElement.GetProperty("activeTenantId").GetGuid();
        await AddAsync(host.Services, personalId, "test-business", true, TenantFeatureSource.Subscription, null);
        using var personalMe = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct);
        Assert.DoesNotContain(personalMe!.RootElement.GetProperty("features").EnumerateArray(), row => row.GetString() == "test-business");
        using var wrongAccess = await client.GetAsync("/test/features/business", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, wrongAccess.StatusCode);
    }

    [Fact]
    public async Task WhatsApp_policy_without_a_session_reads_every_row_of_its_organization_only()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await isolated.Services.SeedDatabaseAsync(Ct);
        var clock = new FakeTimeProvider(isolated.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock))));
        var organizationId = await CreateBusinessAsync(host.Services, "Organización con WhatsApp");
        var otherId = await CreateBusinessAsync(host.Services, "Otra organización con WhatsApp");
        var nowUtc = clock.GetUtcNow().UtcDateTime;

        Assert.False(await IsWhatsAppEnabledAsync(host.Services, organizationId));
        await AddAsync(host.Services, otherId, WhatsAppFeature.Key, true, TenantFeatureSource.Subscription, null);
        Assert.False(await IsWhatsAppEnabledAsync(host.Services, organizationId));
        Assert.True(await IsWhatsAppEnabledAsync(host.Services, otherId));

        await AddAsync(host.Services, organizationId, WhatsAppFeature.Key, false, TenantFeatureSource.Manual, null);
        await AddAsync(host.Services, organizationId, WhatsAppFeature.Key, true, TenantFeatureSource.Trial, nowUtc.AddMinutes(1));
        Assert.True(await IsWhatsAppEnabledAsync(host.Services, organizationId));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.False(await IsWhatsAppEnabledAsync(host.Services, organizationId));
        await AddAsync(host.Services, organizationId, WhatsAppFeature.Key, true, TenantFeatureSource.Approved, null);
        Assert.True(await IsWhatsAppEnabledAsync(host.Services, organizationId));
    }

    [Fact]
    public async Task Platform_tab_and_its_put_read_and_edit_only_the_platform_row()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var activation = new ActivationProbe();
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new TestFeatureCatalog()));
            services.AddSingleton<IModuleActivationObserver>(activation);
        }));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(isolated, client, Ct);
        await SampleAccountsFixture.SeedAsync(host.Services, account.Email.Value, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct);
        using var businessMe = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct);
        var tenantId = businessMe!.RootElement.GetProperty("activeTenantId").GetGuid();
        await PlatformOperators.GrantAsync(host.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        var path = $"/api/platform/tenants/{tenantId:D}/features";
        await AddAsync(host.Services, tenantId, "test-business", true, TenantFeatureSource.Subscription, null);
        var subscription = await ReadRowAsync(host.Services, tenantId, TenantFeatureSource.Subscription);

        // La pestaña no muestra la suscripción: sin fila de Plataforma, el valor de entrada con versión 0.
        var initial = await ReadTabRowAsync(client, path);
        Assert.Equal((false, "Plan", 0u), (initial.Enabled, initial.Source, initial.Version));

        // El PUT crea la fila de Plataforma al lado y no toca la suscripción.
        using var saved = await client.PutAsJsonAsync(path + "/test-business", new
        { enabled = false, source = "Manual", version = 0u, reason = "Apagado manual" }, Ct);
        var manualVersion = await SavedVersion.ReadAsync(saved, Ct);
        Assert.Equal((false, "Manual", manualVersion), await ReadTabRowAsync(client, path));
        Assert.Equal(subscription, await ReadRowAsync(host.Services, tenantId, TenantFeatureSource.Subscription));

        // Con dos filas de Plataforma, que solo arma un test, la pestaña y el PUT toman la más reciente.
        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expiresOn = DateOnly.FromDateTime(nowUtc).AddDays(2);
        await AddAsync(host.Services, tenantId, "test-business", true, TenantFeatureSource.Trial, nowUtc.AddDays(1));
        var trial = await ReadRowAsync(host.Services, tenantId, TenantFeatureSource.Trial);
        Assert.Equal((true, "Trial", trial.Version), await ReadTabRowAsync(client, path));
        using var stale = await client.PutAsJsonAsync(path + "/test-business", new
        { enabled = true, source = "Trial", expiresOn, version = manualVersion, reason = "Versión de la fila vieja" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var extended = await client.PutAsJsonAsync(path + "/test-business", new
        { enabled = true, source = "Trial", expiresOn, version = trial.Version, reason = "Prueba extendida" }, Ct);
        var extendedVersion = await SavedVersion.ReadAsync(extended, Ct);
        Assert.Equal((true, "Trial", extendedVersion), await ReadTabRowAsync(client, path));
        Assert.Equal(subscription, await ReadRowAsync(host.Services, tenantId, TenantFeatureSource.Subscription));
        var manual = await ReadRowAsync(host.Services, tenantId, TenantFeatureSource.Manual);
        Assert.Equal((false, manualVersion), (manual.Enabled, manual.Version));
        // La suscripción ya lo mantenía activo, por lo que extender la prueba no vuelve a despertar el módulo.
        Assert.Empty(activation.Calls);
        Assert.Equal([(tenantId, "test-business"), (tenantId, "test-business")], activation.Changes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_sheet_requires_the_current_approval_to_end_it_without_a_second_activation(bool replaceWithDate)
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var activation = new ActivationProbe();
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new TestFeatureCatalog()));
            services.AddSingleton<IModuleActivationObserver>(activation);
        }));
        using var manager = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var op = await AccountJourney.RegisterAsync(host, manager, Ct);
        var tenantId = await CreateBusinessAsync(host.Services, "Organización con pedido aprobado");
        await PlatformOperators.GrantAsync(host.Services, op.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);
        var basePath = $"/api/platform/tenants/{tenantId:D}";
        var path = basePath + "/features/test-business";
        var start = new DateTime(2026, 1, 6, 1, 30, 0, DateTimeKind.Utc);
        var today = DateOnly.FromDateTime(host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        var original = today.AddDays(30);
        var end = original.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(1).AddHours(3);
        await AddAsync(host.Services, tenantId, "test-business", true, TenantFeatureSource.Approved, end, original, start);
        var tab = await FeatureDetailAsync(manager, basePath);
        Assert.True(tab.GetProperty("on").GetBoolean());
        Assert.False(tab.GetProperty("enabled").GetBoolean());
        Assert.Equal(0u, tab.GetProperty("version").GetUInt32());
        var approval = tab.GetProperty("approvedVersion").GetUInt32();
        var grant = Assert.Single(tab.GetProperty("rows").EnumerateArray());
        Assert.Equal("Request", grant.GetProperty("source").GetString());
        Assert.Equal("2026-01-05", grant.GetProperty("since").GetString());
        DateOnly? expiresOn = replaceWithDate ? today.AddDays(5) : null;
        var change = new { enabled = replaceWithDate, source = replaceWithDate ? "Trial" : "Manual", expiresOn, version = 0u, reason = "Auditoría" };
        using var legacy = await manager.PutAsJsonAsync(path, change, Ct);
        Assert.Equal(HttpStatusCode.Conflict, legacy.StatusCode);
        using var stale = await manager.PutAsJsonAsync(path,
            new { change.enabled, change.source, expiresOn, change.version, change.reason, approvedVersion = approval + 1 }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var succeeded = await manager.PutAsJsonAsync(path,
            new { change.enabled, change.source, expiresOn, change.version, change.reason, approvedVersion = approval }, Ct);
        var version = await SavedVersion.ReadAsync(succeeded, Ct);
        var updated = await FeatureDetailAsync(manager, basePath);
        Assert.Equal(version, updated.GetProperty("version").GetUInt32());
        Assert.Equal(replaceWithDate, updated.GetProperty("on").GetBoolean());
        var stopped = Assert.Single(updated.GetProperty("rows").EnumerateArray(), row => row.GetProperty("source").GetString() == "Request");
        Assert.False(stopped.GetProperty("active").GetBoolean());
        Assert.False(stopped.TryGetProperty("endsOn", out var planned) && planned.ValueKind != JsonValueKind.Null);
        var persisted = await ReadRowAsync(host.Services, tenantId, TenantFeatureSource.Approved);
        Assert.False(persisted.Enabled);
        Assert.Equal(end, persisted.ExpiresAtUtc);
        Assert.Empty(activation.Calls);
        Assert.Single(activation.Changes);
    }

    [Theory]
    [InlineData("America/Argentina/Buenos_Aires", 1, 3)]
    [InlineData("Europe/Madrid", 2, -1)]
    public async Task Sheet_checks_the_last_local_day_before_changing_either_grant_or_the_pending_request(
        string zone, int localDay, int midnightOffset)
    {
        // En el mismo instante Madrid ya está a medianoche del 2 y Buenos Aires todavía en el 1.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var year = isolated.Services.GetRequiredService<TimeProvider>().GetUtcNow().Year + 1;
        var clock = new FakeTimeProvider(new DateTimeOffset(year, 1, 1, 23, 0, 0, TimeSpan.Zero));
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new TestFeatureCatalog()));
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
        }));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(host, owner, "Taller con aprobación", Ct, zone);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        using var manager = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var op = await AccountJourney.RegisterAsync(host, manager, Ct);
        await PlatformOperators.GrantAsync(host.Services, op.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);
        var today = new DateOnly(year, 1, localDay);
        var midnight = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(midnightOffset);
        const string key = "test-business";
        await AddAsync(host.Services, tenantId, key, true, TenantFeatureSource.Trial, midnight, today.AddDays(-1));
        await AddAsync(host.Services, tenantId, key, true, TenantFeatureSource.Approved, midnight.AddDays(31), today.AddDays(30));
        using var offer = await manager.PutAsJsonAsync("/api/platform/modules/" + key,
            new { offered = true, version = 0, reason = "Habilitar pedidos" }, Ct);
        await SavedVersion.ReadAsync(offer, Ct);
        using var pending = await AccountJourney.PostAsync(client, "/api/organization/modules/" + key + "/requests", new { }, Ct);
        Assert.Equal(HttpStatusCode.Created, pending.StatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var request = db.ModuleRequests.AsNoTracking().Where(row => row.TenantId == tenantId && row.FeatureKey == key);
        var original = (await request.SingleAsync(Ct)).Version;
        var path = $"/api/platform/tenants/{tenantId:D}";
        var target = path + "/features/" + key;
        var initial = await FeatureDetailAsync(manager, path);
        var version = initial.GetProperty("version").GetUInt32();
        var approvedVersion = initial.GetProperty("approvedVersion").GetUInt32();
        var expired = Assert.Single(initial.GetProperty("rows").EnumerateArray(), row => !row.GetProperty("active").GetBoolean());
        Assert.Equal(today.AddDays(-1), expired.GetProperty("endsOn").Deserialize<DateOnly>());

        using var invalid = await manager.PutAsJsonAsync(target, new
        { enabled = true, source = "Trial", version, approvedVersion, expiresOn = today.AddDays(-1), reason = "Fecha pasada" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var error = await invalid.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(ModuleRequestErrors.ExpiryInPastCode, error!.RootElement.GetProperty("code").GetString());
        var unchanged = await FeatureDetailAsync(manager, path);
        Assert.True(unchanged.GetProperty("on").GetBoolean());
        Assert.Equal(approvedVersion, unchanged.GetProperty("approvedVersion").GetUInt32());
        Assert.Equal(version, unchanged.GetProperty("version").GetUInt32());
        Assert.Equal(original, (await request.SingleAsync(Ct)).Version);

        using var unlimited = await manager.PutAsJsonAsync(target, new
        { enabled = true, source = "Manual", version, expiresOn = (DateOnly?)null, reason = "Sin fecha" }, Ct);
        var next = await SavedVersion.ReadAsync(unlimited, Ct);
        var permanent = await FeatureDetailAsync(manager, path);
        Assert.True(permanent.GetProperty("on").GetBoolean());
        Assert.Equal(approvedVersion, permanent.GetProperty("approvedVersion").GetUInt32());
        Assert.False(permanent.TryGetProperty("endsOn", out var end) && end.ValueKind != JsonValueKind.Null);
        Assert.NotEqual(original, (await request.SingleAsync(Ct)).Version);

        using var shorten = await manager.PutAsJsonAsync(target, new
        { enabled = true, source = "Trial", version = next, approvedVersion, expiresOn = today, reason = "Hasta hoy" }, Ct);
        await SavedVersion.ReadAsync(shorten, Ct);
        var current = await FeatureDetailAsync(manager, path);
        Assert.True(current.GetProperty("on").GetBoolean());
        Assert.Equal(today, current.GetProperty("endsOn").Deserialize<DateOnly>());
        var trial = await ReadRowAsync(host.Services, tenantId, TenantFeatureSource.Trial);
        Assert.Equal(midnight.AddDays(1), trial.ExpiresAtUtc);
    }

    [Fact]
    public async Task Disabling_an_approval_without_redis_revokes_the_next_request_on_the_other_copy()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var reader = isolated.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("FeatureManagement:test-business:EnabledFor:0:Name", "Tenant");
            builder.ConfigureTestServices(services =>
                services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new TestFeatureCatalog())));
        });
        using var writer = reader.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:cache", "127.0.0.1:1"));
        using var client = reader.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(reader, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(reader, owner, "Nueva sede", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        await AddAsync(reader.Services, tenantId, "test-business", true, TenantFeatureSource.Approved, null);
        using var manager = writer.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var op = await AccountJourney.RegisterAsync(writer, manager, Ct);
        await PlatformOperators.GrantAsync(writer.Services, op.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);

        // La réplica conserva sus entradas. La copia que escribe no puede invalidarlas por Redis.
        var basePath = $"/api/platform/tenants/{tenantId:D}";
        var tab = await FeatureDetailAsync(manager, basePath);
        var approvedVersion = tab.GetProperty("approvedVersion").GetUInt32();
        await AssertBusinessModuleAsync(client, true);
        using var saved = await manager.PutAsJsonAsync(basePath + "/features/test-business",
            new { enabled = false, source = "Manual", version = 0u, approvedVersion, reason = "Fin del acceso" }, Ct);
        await SavedVersion.ReadAsync(saved, Ct);
        await AssertBusinessModuleAsync(client, false);
    }

    private static async Task<JsonElement> FeatureDetailAsync(HttpClient manager, string basePath)
    {
        using var json = await manager.GetFromJsonAsync<JsonDocument>(basePath + "/features", Ct);
        return json!.RootElement.EnumerateArray().Single(row => row.GetProperty("key").GetString() == "test-business").Clone();
    }

    private sealed class ActivationProbe : IModuleActivationObserver
    {
        public List<(Guid TenantId, string FeatureKey)> Calls { get; } = [];

        public List<(Guid TenantId, string FeatureKey)> Changes { get; } = [];

        public Task OnModuleChangedAsync(Guid tenantId, string featureKey, CancellationToken cancellationToken)
        {
            Changes.Add((tenantId, featureKey));
            return Task.CompletedTask;
        }

        public Task OnModuleActivatedAsync(Guid tenantId, string featureKey, CancellationToken cancellationToken)
        {
            Calls.Add((tenantId, featureKey));
            return Task.CompletedTask;
        }
    }

    private static async Task AssertBusinessModuleAsync(HttpClient client, bool enabled)
    {
        using var gate = await client.GetAsync("/test/features/business", Ct);
        Assert.Equal(enabled ? HttpStatusCode.OK : HttpStatusCode.NotFound, gate.StatusCode);
        using var me = await client.GetFromJsonAsync<JsonDocument>("/api/me", Ct);
        var features = me!.RootElement.GetProperty("features").EnumerateArray().Select(row => row.GetString()).ToArray();
        Assert.Equal(enabled, features.Contains("test-business"));
    }

    private static async Task<bool> IsWhatsAppEnabledAsync(IServiceProvider provider, Guid organizationId)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WhatsAppModulePolicy>().IsEnabledAsync(organizationId, Ct);
    }

    private static async Task<(bool Enabled, string? Source, uint Version)> ReadTabRowAsync(HttpClient client, string path)
    {
        using var rows = await client.GetFromJsonAsync<JsonDocument>(path, Ct);
        var row = rows!.RootElement.EnumerateArray().Single(item => item.GetProperty("key").GetString() == "test-business");
        return (row.GetProperty("enabled").GetBoolean(), row.GetProperty("source").GetString(), row.GetProperty("version").GetUInt32());
    }

    private static async Task<(bool Enabled, uint Version, DateTime? ExpiresAtUtc)> ReadRowAsync(IServiceProvider provider, Guid tenantId,
        TenantFeatureSource source)
    {
        await using var scope = provider.CreateAsyncScope();
        var row = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().TenantFeatures.AsNoTracking()
            .SingleAsync(item => item.TenantId == tenantId && item.FeatureKey == "test-business" && item.Source == source, Ct);
        return (row.Enabled, row.Version, row.ExpiresAtUtc);
    }

    /// <summary>Carga una fila directo en la base, con su evento en el mismo commit, como haría el writer de su origen.</summary>
    private static async Task AddAsync(IServiceProvider provider, Guid tenantId, string key, bool enabled, TenantFeatureSource source,
        DateTime? expiresAtUtc, DateOnly? expiresOn = null, DateTime? changedAtUtc = null)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(TenantFeature.Create(tenantId, key, enabled, source, expiresAtUtc, expiresOn, changedAtUtc).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                tenantId, "Fila cargada por el test", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private static async Task<Guid> CreateBusinessAsync(IServiceProvider provider, string name)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var owner = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            Result.Success((await services.GetRequiredService<IUserRepository>().CreateAsync("Dueña de " + name, "es-AR",
                "America/Argentina/Buenos_Aires", ct)).Id), CommitPolicy.OnSuccess, Ct);
        var organization = Tenant.CreateBusiness(name, requiresApproval: false);
        Assert.True(organization.Activate().IsSuccess);
        using var entered = services.GetRequiredService<ITenantScope>().Enter(organization.Id);
        var staged = await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<TenantSpaceProvisioner>().Stage(organization,
                TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [owner.Value], owner.Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(staged.IsSuccess);
        return organization.Id;
    }
}
