using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.PublicSite;
using ArquitecturaBaseMultitenant.Application.Models.Settings;
using ArquitecturaBaseMultitenant.Domain.PublicSite;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Security;

/// <summary>
/// Las cuotas compartidas de E9 sobre una base propia. Dos APIs cuentan en las mismas ventanas; cada IP, persona y
/// organización tiene su cuenta y el sitio público usa la suya. El rechazo es 429 con retryAfter y Retry-After. Plataforma
/// edita las doce cuotas con versión, y sin Redis el consumo sigue en PostgreSQL, sin reiniciarse al caer ni al volver.
/// Cada caso cuenta en un ambiente de Redis propio, así nada de la corrida se mezcla con sus contadores. Las cuotas, en
/// cambio, viven en la configuración de la base que comparte la clase: cada caso fija las suyas antes de preparar nada.
/// </summary>
public sealed class DistributedRateLimitTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string LoginCodeRoute = "/test/login-code-rate-limit";
    private const string ClientIpHeader = "X-Test-Client-IP";
    private const string DeadRedis = "127.0.0.1:1";

    // Las réplicas comparten la clave del HMAC de las IP; cada host de prueba sortearía la suya.
    private static readonly string HashKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_window_engine_admits_an_amount_in_every_bucket_or_none_and_keeps_durable_floors()
    {
        var environment = NewEnvironment();
        await using var host = Host(environment);
        using var client = host.CreateClient();
        var engine = host.Services.GetRequiredService<RedisWindowQuotaCounter>();
        var expiresAtUtc = TimeProvider.System.GetUtcNow().UtcDateTime.AddMinutes(1);
        var subject = new RedisWindowQuotaBucket("window-test:subject", 4, expiresAtUtc, Floor: 2);
        var organization = new RedisWindowQuotaBucket("window-test:organization", 3, expiresAtUtc);

        var reserved = await engine.AdmitAsync([subject, organization], 2);
        Assert.True(reserved.Admitted);
        Assert.Equal([4, 2], reserved.Counts);

        var rejected = await engine.AdmitAsync([subject, organization], 1);
        Assert.False(rejected.Admitted);
        Assert.Equal([4, 2], rejected.Counts);
        Assert.True((await engine.AdmitAsync([organization], 1)).Admitted);

        var nearLimit = new RedisWindowQuotaBucket("window-test:ceiling", int.MaxValue, expiresAtUtc, Floor: int.MaxValue - 1);
        var overflow = await engine.AdmitAsync([nearLimit], 2);
        Assert.False(overflow.Admitted);
        Assert.Equal([int.MaxValue - 1], overflow.Counts);
        Assert.Equal([int.MaxValue], (await engine.AdmitAsync([nearLimit], 1)).Counts);

        await Assert.ThrowsAsync<ArgumentException>(() => engine.AdmitAsync([subject, subject], 1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => engine.AdmitAsync([subject], 0));

        var database = (await host.Services.GetRequiredService<RedisConnection>().GetAsync()).GetDatabase();
        var prefix = host.Services.GetRequiredService<IOptions<CacheOptions>>().Value.KeyPrefix + "{rl}:";
        Assert.Equal("4", (string?)await database.StringGetAsync(prefix + subject.Key));
        var empty = new RedisWindowQuotaBucket("window-test:empty", 1, expiresAtUtc);
        var invalid = new RedisWindowQuotaBucket("window-test:invalid", 1, expiresAtUtc);
        await database.StringSetAsync(prefix + invalid.Key, "one");
        await Assert.ThrowsAsync<RedisServerException>(() => engine.AdmitAsync([empty, invalid], 1));
        Assert.True((await engine.AdmitAsync([empty], 1)).Admitted);
    }

    [Fact]
    public async Task Two_apis_share_each_window_and_a_rejection_tells_when_to_retry()
    {
        await SetLimitsAsync(TestRateLimits.Unlimited with { LoginCode = new(2, 900) });
        var environment = NewEnvironment();
        await using var first = Host(environment);
        await using var second = Host(environment);
        using var firstClient = first.CreateClient();
        using var secondClient = second.CreateClient();

        using (var admitted = await firstClient.GetAsync(LoginCodeRoute, Ct))
            Assert.Equal(HttpStatusCode.NoContent, admitted.StatusCode);
        using (var admitted = await secondClient.GetAsync(LoginCodeRoute, Ct))
            Assert.Equal(HttpStatusCode.NoContent, admitted.StatusCode);
        using var rejected = await firstClient.GetAsync(LoginCodeRoute, Ct);

        await AssertExceededAsync(rejected, 900);
    }

    [Theory]
    [InlineData("/api/auth/login-code", false)]
    [InlineData("/api/account-recovery/preview", true)]
    public async Task Each_ip_counts_apart_on_the_real_login_routes(string path, bool preview)
    {
        await SetLimitsAsync(TestRateLimits.Unlimited with { LoginCode = new(1, 900) });
        await using var host = Host(NewEnvironment());
        using var client = host.CreateClient();
        var (ip, otherIp) = (RandomIp(), RandomIp());

        using var first = await PostCodeAsync(client, path, ip, preview);
        using var other = await PostCodeAsync(client, path, otherIp, preview);
        using var again = await PostCodeAsync(client, path, ip, preview);

        // El primer pedido de cada IP llega a la ruta, que contesta su error de campo; el segundo de la misma IP, no.
        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, other.StatusCode);
        await AssertExceededAsync(again, 900);
    }

    [Theory]
    [InlineData("/api/auth/platform-factor/verify")]
    [InlineData("/api/platform/reauthentication")]
    public async Task Platform_factor_and_reauthentication_enforce_the_login_verify_quota_per_ip(string path)
    {
        await SetLimitsAsync(TestRateLimits.Unlimited with { LoginVerify = new(1, 900) });
        await using var host = Host(NewEnvironment());
        using var client = host.CreateClient();
        var (ip, otherIp) = (RandomIp(), RandomIp());

        using var first = await PostFactorAsync(client, path, ip);
        using var other = await PostFactorAsync(client, path, otherIp);
        using var again = await PostFactorAsync(client, path, ip);

        // El primer pedido de cada IP atraviesa la cuota y llega a la validación de sesión/desafío; el segundo, no.
        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, other.StatusCode);
        await AssertExceededAsync(again, 900);
    }

    [Fact]
    public async Task Each_person_and_each_organization_count_apart_with_their_signed_claims()
    {
        // La preparación registra dos cuentas desde la misma IP: arranca sin topes, no con las del caso anterior.
        await SetLimitsAsync(TestRateLimits.Unlimited);
        await using var host = Host(NewEnvironment());
        using var ownerClient = Browser(host);
        using var memberClient = Browser(host);
        var owner = await AccountJourney.RegisterAsync(host, ownerClient, Ct);
        var member = await AccountJourney.RegisterAsync(host, memberClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Cuotas " + Guid.NewGuid().ToString("N")[..8], Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, member.UserId, Ct);
        await AccountJourney.AuthorizeAsync(ownerClient, "business", Ct, tenantId);
        await AccountJourney.AuthorizeAsync(memberClient, "business", Ct, tenantId);
        // Otra duración de ventana es otra cuenta: lo que gastó la preparación no cuenta acá.
        await SetLimitsAsync(TestRateLimits.Unlimited with { Identity = new(2, 86_400), Tenant = new(3, 86_400) });

        await AssertAdmittedAsync(ownerClient, "/api/me");
        await AssertAdmittedAsync(ownerClient, "/api/me");
        using (var person = await ownerClient.GetAsync("/api/me", Ct))
            await AssertExceededAsync(person, 86_400);
        // El rechazo no gastó la organización: la otra persona todavía entra una vez y completa sus tres.
        await AssertAdmittedAsync(memberClient, "/api/me");
        using (var organization = await memberClient.GetAsync("/api/me", Ct))
            await AssertExceededAsync(organization, 86_400);
        // Una ruta pública con sesión suma su identidad, que ya está llena.
        using var publicSite = await ownerClient.GetAsync("/api/public-site", Ct);
        await AssertExceededAsync(publicSite, 86_400);
    }

    [Fact]
    public async Task The_public_site_counts_its_own_ip_quota_and_leaves_the_main_one_alone()
    {
        await SetLimitsAsync(TestRateLimits.Unlimited with { PublicIp = new(1, 86_400), Ip = new(1, 86_400) });
        await using var host = Host(NewEnvironment());
        using var client = host.CreateClient();

        using (var site = await client.GetAsync("/api/public-site", Ct))
            Assert.Equal(HttpStatusCode.NotFound, site.StatusCode);
        using (var limited = await client.GetAsync("/api/public-site", Ct))
            await AssertExceededAsync(limited, 86_400);
        await AssertAdmittedAsync(client, "/api/contact");
        using var main = await client.GetAsync("/api/contact", Ct);
        await AssertExceededAsync(main, 86_400);
    }

    [Fact]
    public async Task Platform_edits_the_twelve_limits_with_its_version_and_the_next_request_uses_them()
    {
        // El alta del operador arranca sin topes, no con las cuotas del caso anterior.
        await SetLimitsAsync(TestRateLimits.Unlimited);
        await using var host = Host(NewEnvironment());
        using var operatorClient = Browser(host);
        var account = await AccountJourney.RegisterAsync(host, operatorClient, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(operatorClient, "platform", Ct);
        var (version, limits) = await ReadSettingsAsync(operatorClient);
        limits["loginCode"] = new JsonObject { ["permitLimit"] = 1, ["windowSeconds"] = 900 };

        using (var saved = await PutSettingsAsync(operatorClient, version, limits.DeepClone(), "Una sola prueba de código"))
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        // Otra IP: el alta del operador ya gastó la cuota de código de la suya.
        using var anonymous = host.CreateClient();
        var ip = RandomIp();
        using (var admitted = await SendAsync(anonymous, LoginCodeRoute, ip))
            Assert.Equal(HttpStatusCode.NoContent, admitted.StatusCode);
        using (var limited = await SendAsync(anonymous, LoginCodeRoute, ip))
            await AssertExceededAsync(limited, 900);

        using (var stale = await PutSettingsAsync(operatorClient, version, TestLimitsJson(), "Cambio obsoleto"))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
            Assert.Equal("General.ConcurrencyConflict", await CodeAsync(stale));
        }

        var (current, stored) = await ReadSettingsAsync(operatorClient);
        Assert.Equal(1, stored["loginCode"]!["permitLimit"]!.GetValue<int>());
        using (var kept = await PutSettingsAsync(operatorClient, current, null, "Sin tocar las cuotas"))
            Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        var (latest, unchanged) = await ReadSettingsAsync(operatorClient);
        Assert.True(JsonNode.DeepEquals(stored, unchanged));

        var incomplete = unchanged.DeepClone().AsObject();
        incomplete.Remove("publicIp");
        using var invalid = await PutSettingsAsync(operatorClient, latest, incomplete, "Faltan perfiles");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var problem = JsonDocument.Parse(await invalid.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Validation.Failed", problem.RootElement.GetProperty("code").GetString());
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("rateLimits.publicIp", out _));
    }

    [Fact]
    public async Task Without_redis_two_apis_count_together_in_postgres()
    {
        await SetLimitsAsync(TestRateLimits.Unlimited with { LoginCode = new(2, 900) });
        await using var first = Host(NewEnvironment(), DeadRedis);
        await using var second = Host(NewEnvironment(), DeadRedis);
        using var firstClient = first.CreateClient();
        using var secondClient = second.CreateClient();
        var ip = RandomIp();

        await AssertAdmittedAsync(firstClient, LoginCodeRoute, ip);
        await AssertAdmittedAsync(secondClient, LoginCodeRoute, ip);
        using var rejected = await SendAsync(firstClient, LoginCodeRoute, ip);

        await AssertExceededAsync(rejected, 900);
    }

    [Fact]
    public async Task Consumption_continues_when_redis_falls_and_when_it_comes_back()
    {
        await using var redis = new RedisBuilder("redis:8.6").Build();
        await redis.StartAsync(Ct);
        await SetLimitsAsync(TestRateLimits.Unlimited with { LoginCode = new(4, 900) });
        await using var host = Host(NewEnvironment(), redis.GetConnectionString());
        using var client = host.CreateClient();
        var ip = RandomIp();

        var partition = host.Services.GetRequiredService<IPrivacyKeyHasher>().ForRequestAddress(ip);

        await AssertAdmittedAsync(client, LoginCodeRoute, ip);
        await redis.PauseAsync(Ct);
        // Sin Redis cuenta PostgreSQL, sembrado con lo que ya se había gastado.
        await AssertAdmittedAsync(client, LoginCodeRoute, ip);
        await AssertAdmittedAsync(client, LoginCodeRoute, ip);
        Assert.Equal(3, await DurableCountAsync(partition));
        await redis.UnpauseAsync(Ct);
        await WaitHealthyAsync(client);
        // Al volver, Redis sigue desde lo que contó PostgreSQL: la cuarta entra y la quinta no.
        await AssertAdmittedAsync(client, LoginCodeRoute, ip);
        using var rejected = await SendAsync(client, LoginCodeRoute, ip);

        await AssertExceededAsync(rejected, 900);
        await using var connection = await ConnectionMultiplexer.ConnectAsync(redis.GetConnectionString());
        var server = connection.GetServer(connection.GetEndPoints().Single());
        var key = Assert.Single(await server.KeysAsync(pattern: "*{rl}:loginCode:*").ToArrayAsync(Ct));
        Assert.EndsWith(partition, key.ToString(), StringComparison.Ordinal);
        Assert.Equal(4, (int)await connection.GetDatabase().StringGetAsync(key));
    }

    [Fact]
    public async Task Cleanup_removes_only_the_durable_counters_of_finished_windows()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var nowUtc = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var finished = "cleanup:60:0:" + Guid.NewGuid().ToString("N");
        var current = "cleanup:60:1:" + Guid.NewGuid().ToString("N");
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."RateLimitCounters" ("Key", "Count", "ExpiresAtUtc")
            VALUES ({finished}, 3, {nowUtc.AddMinutes(-1)}), ({current}, 3, {nowUtc.AddMinutes(1)})
            """, Ct);

        await ActivatorUtilities.CreateInstance<RateLimitCounterCleanupJob>(factory.Services).RunAsync(Ct);

        var left = await context.Database.SqlQuery<string>($"""
            SELECT "Key" AS "Value" FROM platform."RateLimitCounters" WHERE "Key" IN ({finished}, {current})
            """).ToListAsync(Ct);
        Assert.Equal([current], left);
    }

    [Fact]
    public async Task Cleanup_drains_more_than_one_batch_of_expired_durable_counters()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var nowUtc = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var prefix = "cleanup-batch:" + Guid.NewGuid().ToString("N") + ":";
        var activeKey = prefix + "active";
        var expiredAtUtc = nowUtc.AddMinutes(-5);
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."RateLimitCounters" ("Key", "Count", "ExpiresAtUtc")
            SELECT {prefix} || g::text, 1, {expiredAtUtc}
            FROM generate_series(1, 2500) AS g
            """, Ct);
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."RateLimitCounters" ("Key", "Count", "ExpiresAtUtc")
            VALUES ({activeKey}, 2, {nowUtc.AddMinutes(5)})
            """, Ct);

        await ActivatorUtilities.CreateInstance<RateLimitCounterCleanupJob>(factory.Services).RunAsync(Ct);

        var pattern = prefix + "%";
        var left = await context.Database.SqlQuery<string>($"""
            SELECT "Key" AS "Value" FROM platform."RateLimitCounters" WHERE "Key" LIKE {pattern}
            """).ToListAsync(Ct);
        Assert.Equal([activeKey], left);
    }

    [Fact]
    public async Task Redis_failure_on_one_profile_does_not_force_postgres_reads_for_other_profiles_or_past_its_window()
    {
        await using var redis = new RedisBuilder("redis:8.6").Build();
        await redis.StartAsync(Ct);
        var cacheOptions = Options.Create(new CacheOptions
        {
            Environment = NewEnvironment(),
            ConnectionString = redis.GetConnectionString(),
            ConnectTimeoutMilliseconds = 500,
            OperationTimeoutMilliseconds = 250,
        });
        await using var connection = new RedisConnection(cacheOptions);
        var scopeCounter = new CountingScopeFactory(factory.Services.GetRequiredService<IServiceScopeFactory>());
        var baseUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        // Arranca en el límite de una ventana de 15 min futura para que PXAT en Redis sea siempre futuro.
        var windowStartUtc = RateLimitWindow.Of(baseUtc, new RateLimitQuota(1, 900)).EndUtc;
        var clock = new FakeTimeProvider(new DateTimeOffset(windowStartUtc, TimeSpan.Zero));
        var counter = new RedisRateLimitCounter(new RedisWindowQuotaCounter(connection, cacheOptions), scopeCounter,
            factory.Services.GetRequiredService<CacheMetrics>(), clock, NullLogger<RedisRateLimitCounter>.Instance);

        var ipQuota = new RateLimitQuota(10, 60);
        var publicIpQuota = new RateLimitQuota(10, 60);
        var loginCodeQuota = new RateLimitQuota(10, 900);
        var partition = "p-" + Guid.NewGuid().ToString("N");

        RateLimitBucket Bucket(RateLimitProfile profile, RateLimitQuota quota) =>
            new(profile, partition, quota, RateLimitWindow.Of(clock.GetUtcNow().UtcDateTime, quota));

        // Conexión cálida y sin lecturas durables mientras Redis responde.
        var warmup = await counter.TryAdmitAsync([Bucket(RateLimitProfile.Ip, ipQuota)], Ct);
        Assert.NotNull(warmup);
        Assert.True(warmup.Admitted);
        Assert.Equal(0, scopeCounter.Created);

        // Caída de Redis con un perfil de 60 s (Ip) y otro de 15 min (LoginCode) en el mismo pedido.
        await redis.PauseAsync(Ct);
        var fallen = await counter.TryAdmitAsync(
            [Bucket(RateLimitProfile.Ip, ipQuota), Bucket(RateLimitProfile.LoginCode, loginCodeQuota)], Ct);
        Assert.Null(fallen);

        await redis.UnpauseAsync(Ct);
        await WaitRedisReadyAsync(connection);

        // Otro perfil (PublicIp) no quedó afectado por la caída: no consulta PostgreSQL.
        clock.Advance(TimeSpan.FromSeconds(10));
        var unrelated = await counter.TryAdmitAsync([Bucket(RateLimitProfile.PublicIp, publicIpQuota)], Ct);
        Assert.NotNull(unrelated);
        Assert.Equal(0, scopeCounter.Created);

        // Ip dentro de su ventana de 60 s sí consulta PostgreSQL para conservar lo contado durante la caída.
        clock.Advance(TimeSpan.FromSeconds(10));
        var ipRecovering = await counter.TryAdmitAsync([Bucket(RateLimitProfile.Ip, ipQuota)], Ct);
        Assert.NotNull(ipRecovering);
        Assert.Equal(1, scopeCounter.Created);

        // Pasada la ventana de 60 s de Ip (aunque LoginCode siga en su ventana de 15 min), Ip deja de leer PostgreSQL.
        clock.Advance(TimeSpan.FromSeconds(45));
        var ipNextWindow = await counter.TryAdmitAsync([Bucket(RateLimitProfile.Ip, ipQuota)], Ct);
        Assert.NotNull(ipNextWindow);
        Assert.Equal(1, scopeCounter.Created);

        // LoginCode sigue en su propia ventana de 15 min: todavía consulta PostgreSQL.
        var loginRecovering = await counter.TryAdmitAsync([Bucket(RateLimitProfile.LoginCode, loginCodeQuota)], Ct);
        Assert.NotNull(loginRecovering);
        Assert.Equal(2, scopeCounter.Created);

        // Pasada la ventana de 15 min de LoginCode, también deja de consultar PostgreSQL.
        clock.Advance(TimeSpan.FromMinutes(15));
        var loginNextWindow = await counter.TryAdmitAsync([Bucket(RateLimitProfile.LoginCode, loginCodeQuota)], Ct);
        Assert.NotNull(loginNextWindow);
        Assert.Equal(2, scopeCounter.Created);
    }

    [Fact]
    public async Task Initial_whatsapp_webhook_profile_allows_three_thousand_requests_per_minute()
    {
        var expected = new RateLimitQuota(3_000, 60);
        Assert.Equal(expected, PlatformRateLimits.Initial.For(RateLimitProfile.WhatsAppWebhook));
        Assert.Equal(expected, new RateLimitOptions().ToLimits().WhatsAppWebhook);

        await SetLimitsAsync(PlatformRateLimits.Initial);
        await using var scope = factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<IPlatformSettingsReader>().FindRateLimitsAsync(Ct);
        Assert.Equal(expected, stored?.WhatsAppWebhook);
    }

    [Fact]
    public async Task Stage_one_cuts_public_ip_before_public_site_reader_and_missing_slugs_never_write_to_redis()
    {
        await SetLimitsAsync(TestRateLimits.Unlimited with { PublicIp = new(1, 86_400) });
        var environment = NewEnvironment();
        var siteReads = new CountingPublicSiteProbe();
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Cache:Environment", environment);
            builder.UseSetting("Authentication:LoginCode:HashKey", HashKey);
            builder.UseSetting("Authentication:Issuer", "https://plataforma.test/");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IStartupFilter, ClientIpStartupFilter>();
                var registration = services.Last(service => service.ServiceType == typeof(IPublicSiteReader));
                services.Replace(ServiceDescriptor.Scoped<IPublicSiteReader>(provider => new CountingPublicSiteReader(
                    (IPublicSiteReader)ActivatorUtilities.CreateInstance(provider, registration.ImplementationType!),
                    siteReads)));
            });
        });
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://plataforma.test"), AllowAutoRedirect = false });

        // 1. Subdominio inexistente: 1 consulta a PublicSiteReader, 0 entradas s:<slug> en Redis, y el 2.º pedido de la misma IP
        //    corta en el tramo 1 con 429 sin volver a llamar a PublicSiteReader.
        var missingSlug = "noexiste-" + Guid.NewGuid().ToString("N")[..10];
        var ip1 = RandomIp();
        using (var firstMissing = await GetPublicSiteAsync(client, missingSlug, ip1))
        {
            Assert.Equal(HttpStatusCode.NotFound, firstMissing.StatusCode);
        }

        Assert.Equal(1, siteReads.Calls);
        await using var redis = await ConnectionMultiplexer.ConnectAsync(factory.CacheConnectionString);
        var server = redis.GetServers().Single();
        Assert.Empty(server.Keys(pattern: $"arquitecturabasemt:{environment}:*:s:{missingSlug}:*"));

        using (var rejectedMissing = await GetPublicSiteAsync(client, missingSlug, ip1))
        {
            await AssertExceededAsync(rejectedMissing, 86_400);
        }

        Assert.Equal(1, siteReads.Calls);

        // 2. Subdominio existente publicado: se cachea bajo s:<slug>, el 2.º pedido con otra IP sale de Redis sin SQL a PublicPages,
        //    y despublicar invalida la generación en el acto.
        var existingSlug = "tienda-" + Guid.NewGuid().ToString("N")[..10];
        var sqlProbe = new SqlCommandCounter();
        await using var trackedHost = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Cache:Environment", environment);
            builder.UseSetting("Authentication:LoginCode:HashKey", HashKey);
            builder.UseSetting("Authentication:Issuer", "https://plataforma.test/");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IStartupFilter, ClientIpStartupFilter>();
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(sqlProbe));
            });
        });
        using var ownerClient = Browser(trackedHost);
        var owner = await AccountJourney.RegisterAsync(trackedHost, ownerClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Sitio " + existingSlug, Ct);
        await PublishSiteAsync(trackedHost.Services, tenantId, existingSlug);

        using var publicClient = trackedHost.CreateClient(new() { BaseAddress = new Uri("https://plataforma.test"), AllowAutoRedirect = false });
        sqlProbe.Reset();
        using (var firstHit = await GetPublicSiteAsync(publicClient, existingSlug, RandomIp()))
        {
            Assert.Equal(HttpStatusCode.OK, firstHit.StatusCode);
        }

        // En el miss corren las 2 lecturas (PublicSiteReader.FindBySlugAsync + PublicPageReader.FindPublishedAsync).
        Assert.Equal(2, sqlProbe.CountContaining("\"PublicPages\""));
        Assert.NotEmpty(server.Keys(pattern: $"arquitecturabasemt:{environment}:*:s:{existingSlug}:*"));

        sqlProbe.Reset();
        using (var cachedHit = await GetPublicSiteAsync(publicClient, existingSlug, RandomIp()))
        {
            Assert.Equal(HttpStatusCode.OK, cachedHit.StatusCode);
        }

        // En el hit s:<slug> sale de Redis: PublicSiteReader hace 0 SQL y solo queda la lectura de PublicPageReader.
        Assert.Equal(1, sqlProbe.CountContaining("\"PublicPages\""));

        await UnpublishSiteAsync(trackedHost.Services, tenantId);
        using (var afterUnpublish = await GetPublicSiteAsync(publicClient, existingSlug, RandomIp()))
        {
            Assert.Equal(HttpStatusCode.NotFound, afterUnpublish.StatusCode);
        }
    }

    [Fact]
    public async Task Evicted_ex_member_never_spends_organization_quota_and_warm_request_reads_cache_generations_once()
    {
        await SetLimitsAsync(TestRateLimits.Unlimited);
        var environment = NewEnvironment();
        var sqlProbe = new SqlCommandCounter();
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Cache:Environment", environment);
            builder.UseSetting("Authentication:LoginCode:HashKey", HashKey);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IStartupFilter, ClientIpStartupFilter>();
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(sqlProbe));
            });
        });

        using var ownerClient = Browser(host);
        using var exMemberClient = Browser(host);
        var owner = await AccountJourney.RegisterAsync(host, ownerClient, Ct);
        var exMember = await AccountJourney.RegisterAsync(host, exMemberClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Ex miembro " + Guid.NewGuid().ToString("N")[..8], Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, exMember.UserId, Ct);
        await AccountJourney.AuthorizeAsync(ownerClient, "business", Ct, tenantId);
        await AccountJourney.AuthorizeAsync(exMemberClient, "business", Ct, tenantId);

        // Calentamos las cachés del dueño con una llamada previa y medimos las lecturas de generaciones de un pedido completo.
        using (var warmup = await ownerClient.GetAsync("/api/roles/filter-counts", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, warmup.StatusCode);
        }

        sqlProbe.Reset();
        using (var warmRequest = await ownerClient.GetAsync("/api/roles/filter-counts", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, warmRequest.StatusCode);
        }

        Assert.Equal(1, sqlProbe.CountContaining("\"CacheTagVersions\""));

        // Echamos al miembro mientras conserva su token firmado con tenant_id.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var entered = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = services.GetRequiredService<ApplicationDbContext>();
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
                async ct =>
                {
                    var tracked = await db.Members.SingleAsync(row => row.Id == memberId, ct);
                    return tracked.Remove();
                },
                CommitPolicy.OnSuccess,
                Ct);
        }

        // Fijamos la cuota de la organización en 1 solo pedido disponible.
        await SetLimitsAsync(TestRateLimits.Unlimited with { Tenant = new(1, 86_400) });

        // El ex-miembro golpea una ruta privada (403) y /api/me (200 sin alcance de organización): ninguna gasta Tenant.
        using (var forbidden = await exMemberClient.GetAsync("/api/roles/filter-counts", Ct))
        {
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        using (var globalMe = await exMemberClient.GetAsync("/api/me", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, globalMe.StatusCode);
        }

        // El dueño legítimo conserva intacto el único cupo de su organización, y el siguiente ya responde 429.
        await AssertAdmittedAsync(ownerClient, "/api/me");
        using var exhausted = await ownerClient.GetAsync("/api/me", Ct);
        await AssertExceededAsync(exhausted, 86_400);
    }

    private WebApplicationFactory<Program> Host(string environment, string? redis = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Cache:Environment", environment);
            builder.UseSetting("Authentication:LoginCode:HashKey", HashKey);
            if (redis is not null) builder.UseSetting("ConnectionStrings:cache", redis);
            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, ClientIpStartupFilter>());
        });

    private static HttpClient Browser(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static string NewEnvironment() => "rl-" + Guid.NewGuid().ToString("N")[..20];

    private static string RandomIp() =>
        string.Join('.', [10, .. RandomNumberGenerator.GetBytes(3).Select(part => (int)part)]);

    private async Task SetLimitsAsync(PlatformRateLimits limits)
    {
        await TestRateLimits.SetAsync(factory.Services, limits, Ct);
        // Las ventanas van con el reloj real y empiezan en hora redonda. El caso que cruza de una a otra reparte lo gastado en
        // las dos y nunca llega al tope: si a la de 15 minutos le queda menos de uno, arranca en la próxima.
        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        var left = RateLimitWindow.Of(nowUtc, new RateLimitQuota(1, 900)).EndUtc - nowUtc;
        if (left < TimeSpan.FromMinutes(1)) await Task.Delay(left + TimeSpan.FromSeconds(1), Ct);
    }

    private async Task<int> DurableCountAsync(string partition)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var key = "loginCode:%:" + partition;
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database
            .SqlQuery<int>($"""SELECT "Count" AS "Value" FROM platform."RateLimitCounters" WHERE "Key" LIKE {key}""")
            .SingleAsync(Ct);
    }

    private static async Task WaitHealthyAsync(HttpClient client)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            // Sin Redis la readiness responde 200 en Degraded (ADR 0058): vuelve cuando dice Healthy.
            using var health = await client.GetAsync("/health", Ct);
            if (await health.Content.ReadAsStringAsync(Ct) == "Healthy") return;
            await Task.Delay(TimeSpan.FromMilliseconds(200), Ct);
        }

        Assert.Fail("Redis did not come back.");
    }

    private static async Task WaitRedisReadyAsync(RedisConnection connection)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            try
            {
                await (await connection.GetAsync()).GetDatabase().PingAsync();
                return;
            }
            catch (Exception exception) when (exception is RedisException or TimeoutException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
            }
        }

        Assert.Fail("Redis did not become ready after unpause.");
    }

    private static JsonObject TestLimitsJson() =>
        JsonSerializer.SerializeToNode(TestRateLimits.Unlimited, Web)!
            .AsObject();

    private static async Task<(uint Version, JsonObject Limits)> ReadSettingsAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/platform/settings", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var settings = (await response.Content.ReadFromJsonAsync<JsonObject>(Ct))!;
        return (settings["version"]!.GetValue<uint>(), settings["rateLimits"]!.DeepClone().AsObject());
    }

    private static Task<HttpResponseMessage> PutSettingsAsync(HttpClient client, uint version, JsonNode? limits,
        string reason) =>
        client.PutAsJsonAsync("/api/platform/settings", new JsonObject
        {
            ["consumerSignup"] = "Open",
            ["businessSignup"] = "Open",
            ["maxOwnedOrganizations"] = 1,
            ["salesEmail"] = "ventas@example.com",
            ["supportEmail"] = "soporte@example.com",
            ["version"] = version,
            ["reason"] = reason,
            ["rateLimits"] = limits,
        }, Ct);

    private static async Task<HttpResponseMessage> PostCodeAsync(HttpClient client, string path, string ip, bool preview)
    {
        var email = $"rate-{Guid.NewGuid():N}@example.test";
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(preview ? (object)new { previousEmail = email } : new { email }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        request.Headers.Add(ClientIpHeader, ip);
        return await client.SendAsync(request, Ct);
    }

    private static async Task<HttpResponseMessage> PostFactorAsync(HttpClient client, string path, string ip)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new { method = "authenticator", code = "000000" }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        request.Headers.Add(ClientIpHeader, ip);
        return await client.SendAsync(request, Ct);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, string ip)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(ClientIpHeader, ip);
        return await client.SendAsync(request, Ct);
    }

    private static async Task AssertAdmittedAsync(HttpClient client, string path, string? ip = null)
    {
        using var response = ip is null ? await client.GetAsync(path, Ct) : await SendAsync(client, path, ip);
        Assert.True(response.StatusCode != HttpStatusCode.TooManyRequests, path + " was rejected by a quota.");
        Assert.True(response.IsSuccessStatusCode, path + " answered " + (int)response.StatusCode);
    }

    private static async Task AssertExceededAsync(HttpResponseMessage response, int windowSeconds)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(RateLimitErrors.ExceededCode, body.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("traceId").GetString()));
        var seconds = body.RootElement.GetProperty("retryAfter").GetInt32();
        Assert.InRange(seconds, 1, windowSeconds);
        Assert.Equal(seconds.ToString(CultureInfo.InvariantCulture), Assert.Single(response.Headers.GetValues("Retry-After")));
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return body.RootElement.GetProperty("code").GetString();
    }

    /// <summary>La IP del cliente de cada pedido, como la dejaría un proxy confiable.</summary>
    private sealed class ClientIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, following) =>
            {
                if (context.Request.Headers.TryGetValue(ClientIpHeader, out var value)
                    && IPAddress.TryParse(value.ToString(), out var ip))
                    context.Connection.RemoteIpAddress = ip;
                return following(context);
            });
            next(app);
        };
    }

    private sealed class CountingScopeFactory(IServiceScopeFactory inner) : IServiceScopeFactory
    {
        private int _created;
        internal int Created => Volatile.Read(ref _created);

        public IServiceScope CreateScope()
        {
            Interlocked.Increment(ref _created);
            return inner.CreateScope();
        }
    }

    private static async Task<HttpResponseMessage> GetPublicSiteAsync(HttpClient client, string slug, string ip)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://{slug}.plataforma.test/api/public-site");
        request.Headers.Add(ClientIpHeader, ip);
        return await client.SendAsync(request, Ct);
    }

    private static async Task PublishSiteAsync(IServiceProvider root, Guid tenantId, string slug)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
            async ct =>
            {
                var tenant = await db.Tenants.SingleAsync(row => row.Id == tenantId, ct);
                Assert.True(tenant.SetSlug(TenantSlug.Create(slug).Value).IsSuccess);
                var page = await db.PublicPages.SingleOrDefaultAsync(ct);
                if (page is null)
                {
                    page = PublicPage.Create();
                    db.PublicPages.Add(page);
                }

                Assert.True(page.UpdateContent("Tienda " + slug, null, null, null, null, null).IsSuccess);
                Assert.True(page.Publish(nowUtc).IsSuccess);
                return Result.Success();
            },
            CommitPolicy.OnSuccess,
            Ct);
    }

    private static async Task UnpublishSiteAsync(IServiceProvider root, Guid tenantId)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
            async ct =>
            {
                var page = await db.PublicPages.SingleAsync(ct);
                return page.Unpublish();
            },
            CommitPolicy.OnSuccess,
            Ct);
    }

    private sealed class CountingPublicSiteProbe
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public void Increment() => Interlocked.Increment(ref _calls);
    }

    private sealed class CountingPublicSiteReader(IPublicSiteReader inner, CountingPublicSiteProbe probe) : IPublicSiteReader
    {
        public Task<PublicSiteRow?> FindBySlugAsync(string normalizedSlug, CancellationToken cancellationToken)
        {
            probe.Increment();
            return inner.FindBySlugAsync(normalizedSlug, cancellationToken);
        }
    }

    private sealed class SqlCommandCounter : DbCommandInterceptor
    {
        private readonly Lock _sync = new();
        private readonly List<string> _commands = [];

        public void Reset()
        {
            lock (_sync)
            {
                _commands.Clear();
            }
        }

        public int CountContaining(string fragment)
        {
            lock (_sync)
            {
                return _commands.Count(sql => sql.Contains(fragment, StringComparison.Ordinal));
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Record(command.CommandText);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Record(command.CommandText);
            return ValueTask.FromResult(result);
        }

        private void Record(string sql)
        {
            lock (_sync)
            {
                _commands.Add(sql);
            }
        }
    }
}
