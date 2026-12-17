using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using StackExchange.Redis;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Resilience;

/// <summary>
/// KAN-729: las fallas de red que no son «apagado», con <see cref="TcpFaultProxy"/> entre la Api y sus contenedores. Un Redis
/// que contesta 5 s tarde no estira el pedido más allá de sus timeouts; una base que se corta en medio de la transacción no
/// deja nada a medias, responde 503 con ProblemDetails y el reintento entra cuando la red vuelve; y un mensaje de RabbitMQ
/// cuyo commit llegó pero cuya respuesta se perdió se reintenta sin duplicar el aviso. Clase con su propia base: el host de
/// la fábrica nunca arranca, así ningún otro host consume los mensajes de la prueba.
/// </summary>
public sealed class NetworkFaultTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly TimeSpan SlowRedis = TimeSpan.FromSeconds(5);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// ADR 0058: sin Redis la copia sigue atendiendo. Con la conexión a Redis ya abierta y sus respuestas 5 s tarde (no caído:
    /// el socket sigue vivo), <c>/api/me</c> responde 200 desde PostgreSQL antes de que llegue una sola respuesta de Redis:
    /// cada operación se corta a su <c>Cache:OperationTimeoutMilliseconds</c>.
    /// </summary>
    [Fact]
    public async Task With_redis_answering_five_seconds_late_a_request_answers_from_postgres_within_its_cache_timeouts()
    {
        var redis = ConfigurationOptions.Parse(factory.CacheConnectionString);
        var endpoint = ToDns(redis.EndPoints.Single());
        await using var proxy = TcpFaultProxy.Start(endpoint.Host, endpoint.Port);
        redis.EndPoints.Clear();
        redis.EndPoints.Add(IPAddress.Loopback, proxy.Port);
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:cache", redis.ToString()));
        using var client = Client(host);
        await AccountJourney.RegisterAsync(host, client, Ct);
        using (var warm = await client.GetAsync("/api/me", Ct))
            Assert.Equal(HttpStatusCode.OK, warm.StatusCode);

        proxy.ResponseDelay = SlowRedis;
        var elapsed = Stopwatch.StartNew();
        using var me = await client.GetAsync("/api/me", Ct);
        elapsed.Stop();
        TestContext.Current.TestOutputHelper?.WriteLine($"/api/me con Redis lento: {elapsed.Elapsed.TotalMilliseconds:F0} ms");

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.True(elapsed.Elapsed < RequestBudget,
            $"/api/me tardó {elapsed.Elapsed.TotalMilliseconds:F0} ms con Redis lento; el tope es {RequestBudget.TotalMilliseconds:F0} ms.");
    }

    /// <summary>
    /// Guardado (regla 2): la base se corta con lo escrito adentro de la transacción y antes del commit. No queda ni el rol
    /// ni el avance de la generación de su caché, la respuesta es 503 con ProblemDetails (<c>code</c> y <c>traceId</c>) y, cuando la red vuelve, el
    /// mismo pedido con la misma clave de idempotencia lo crea una sola vez.
    /// </summary>
    [Fact]
    public async Task A_database_cut_inside_the_transaction_leaves_nothing_answers_503_and_the_retry_creates_it_once()
    {
        var database = new NpgsqlConnectionStringBuilder(factory.RuntimeConnectionString);
        await using var proxy = TcpFaultProxy.Start(database.Host!, database.Port);
        var cut = new CutBeforeCommit(proxy);
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
                services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(ThroughProxy(database, proxy))));
            builder.ConfigureTestServices(services => cut.Replace(services));
        });
        using var client = Client(host);
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(host, owner, "Corte de base " + Guid.NewGuid().ToString("N")[..8], Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct);
        var name = "Rol cortado " + Guid.NewGuid().ToString("N")[..8];
        var key = Guid.NewGuid().ToString("D");

        var generation = await RolesGenerationAsync(tenantId);

        cut.Arm();
        using (var failed = await PostRoleAsync(client, name, key))
        {
            Assert.True(cut.Fired, "The cut never reached the role transaction.");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
            Assert.Equal("application/problem+json", failed.Content.Headers.ContentType?.MediaType);
            using var problem = JsonDocument.Parse(await failed.Content.ReadAsStringAsync(Ct));
            Assert.Equal("Http.ServiceUnavailable", problem.RootElement.GetProperty("code").GetString());
            Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("traceId").GetString()));
        }

        Assert.Equal(0, await CountRolesAsync(tenantId, name));
        Assert.Equal(generation, await RolesGenerationAsync(tenantId));

        using (var retried = await PostRoleAsync(client, name, key))
            Assert.True(retried.StatusCode == HttpStatusCode.Created, await retried.Content.ReadAsStringAsync(Ct));
        Assert.Equal(1, await CountRolesAsync(tenantId, name));
        Assert.True(await RolesGenerationAsync(tenantId) > generation);
    }

    /// <summary>
    /// Entrega «al menos una vez» (trabajos-de-fondo): el commit del aviso de «Recuperar mi cuenta» llega a la base, pero la
    /// respuesta se pierde y la red se corta, así que el consumidor ve una falla. RabbitMQ reintenta el mensaje, el reintento
    /// encuentra la marca ya confirmada y termina bien, y la cuenta recibe un solo aviso.
    /// </summary>
    [Fact]
    public async Task A_message_whose_commit_landed_but_whose_answer_was_lost_is_retried_without_a_second_notice()
    {
        var database = new NpgsqlConnectionStringBuilder(factory.RuntimeConnectionString);
        await using var proxy = TcpFaultProxy.Start(database.Host!, database.Port);
        var attempts = new NoticeAttempts(proxy, async id => await CountAsync(
            """SELECT count(*) FROM platform."AccountRecoveryNotices" WHERE "Id" = @id""", ("id", id)) > 0);
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
                services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(ThroughProxy(database, proxy))));
            builder.ConfigureTestServices(services => attempts.Replace(services));
        });
        using var person = Client(host);
        var account = await AccountJourney.RegisterAsync(host, person, Ct);
        var noticesBefore = await CountNoticeOutboxAsync(account.UserId);
        using var anonymous = Client(host);
        var newEmail = $"corte-aviso-{Guid.NewGuid():N}@example.test";

        await RecoveryJourney.SubmitAsync(host, anonymous, newEmail, account.Email.Value, Ct);

        var first = await attempts.Next.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.NotNull(first.Failure);
        // El escenario es el de una respuesta perdida: la marca y el aviso ya estaban confirmados cuando el consumidor falló.
        Assert.Equal(1, await CountRecoveryNoticesAsync(newEmail));
        Assert.Equal(noticesBefore + 1, await CountNoticeOutboxAsync(account.UserId));

        var second = await attempts.Next.WaitAsync(TimeSpan.FromSeconds(60), Ct);
        Assert.True(second.Failure is null, $"The retry failed with {second.Failure}.");
        Assert.True(second.Result!.IsSuccess, $"The retry failed with {second.Result.Error.Code}.");
        Assert.Equal(1, await CountRecoveryNoticesAsync(newEmail));
        Assert.Equal(noticesBefore + 1, await CountNoticeOutboxAsync(account.UserId));
    }

    /// <summary>
    /// Menos que la demora de Redis: ninguna operación esperó su respuesta. Hoy son unas siete en serie (la cuota y la lectura
    /// y la escritura de cada caché), cada una cortada a los 500 ms: unos 3,6 s.
    /// </summary>
    private static readonly TimeSpan RequestBudget = SlowRedis;

    private static DnsEndPoint ToDns(EndPoint endpoint) => endpoint switch
    {
        DnsEndPoint dns => dns,
        IPEndPoint ip => new DnsEndPoint(ip.Address.ToString(), ip.Port),
        _ => throw new InvalidOperationException("Unexpected Redis endpoint."),
    };

    private static string ThroughProxy(NpgsqlConnectionStringBuilder database, TcpFaultProxy proxy) =>
        new NpgsqlConnectionStringBuilder(database.ConnectionString) { Host = "127.0.0.1", Port = proxy.Port }.ConnectionString;

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<HttpResponseMessage> PostRoleAsync(HttpClient client, string name, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/roles")
        {
            Content = JsonContent.Create(new
            {
                name,
                description = (string?)null,
                scope = "Organization",
                companyId = (Guid?)null,
                permissions = new[] { Permissions.Roles.Read },
            }),
        };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request, Ct);
    }

    private Task<long> CountRolesAsync(Guid tenantId, string name) => CountAsync(
        """SELECT count(*) FROM tenant."Roles" WHERE "TenantId" = @tenant AND "Name" = @name""",
        ("tenant", tenantId), ("name", name));

    /// <summary>La generación de la caché de roles, que avanza en la misma transacción que guarda el rol.</summary>
    private Task<long> RolesGenerationAsync(Guid tenantId) => CountAsync(
        """SELECT coalesce(max("Generation"), 0) FROM platform."CacheTagVersions" WHERE "Tag" = @tag""",
        ("tag", CacheTags.Roles(tenantId)));

    private Task<long> CountRecoveryNoticesAsync(string newEmail) => CountAsync(
        """
        SELECT count(*) FROM platform."AccountRecoveryNotices" n
        JOIN platform."AccountRecoveryRequests" r ON r."Id" = n."Id" WHERE r."NewMethodValue" = @email
        """,
        ("email", newEmail));

    private Task<long> CountNoticeOutboxAsync(Guid userId) => CountAsync(
        """SELECT count(*) FROM platform."OutboxMessages" WHERE "UserId" = @user""", ("user", userId));

    /// <summary>Cuenta como superusuario y sin pasar por el proxy: lo que de verdad quedó en la base.</summary>
    private async Task<long> CountAsync(string sql, params (string Name, object Value)[] parameters)
    {
        var connectionString = new NpgsqlConnectionStringBuilder(factory.BootstrapConnectionString)
        {
            Database = factory.DatabaseName,
            Pooling = false,
        }.ConnectionString;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    /// <summary>
    /// Envuelve la unidad de trabajo real: con la prueba armada, guarda adentro de la transacción lo que agregó el pedido de
    /// un rol nuevo y corta todas las conexiones del proxy antes de devolver, así el commit sale por un socket muerto.
    /// </summary>
    private sealed class CutBeforeCommit(TcpFaultProxy proxy)
    {
        private int _armed;
        private int _fired;

        public bool Fired => Volatile.Read(ref _fired) == 1;

        public void Arm() => Volatile.Write(ref _armed, 1);

        public void Replace(IServiceCollection services)
        {
            var registration = services.Last(service => service.ServiceType == typeof(IUnitOfWork));
            services.RemoveAll<IUnitOfWork>();
            services.AddScoped<IUnitOfWork>(provider => new CuttingUnitOfWork(
                (IUnitOfWork)(registration.ImplementationFactory?.Invoke(provider)
                    ?? ActivatorUtilities.CreateInstance(provider, registration.ImplementationType!)),
                provider.GetRequiredService<ApplicationDbContext>(), this));
        }

        private async Task CutIfArmedAsync(ApplicationDbContext db, CancellationToken ct)
        {
            if (!db.ChangeTracker.Entries<Domain.Authorization.Role>().Any(entry => entry.State == EntityState.Added)
                || Interlocked.Exchange(ref _armed, 0) == 0)
            {
                return;
            }

            await db.SaveChangesAsync(ct);
            Assert.True(proxy.CutAll() > 0);
            Volatile.Write(ref _fired, 1);
        }

        private sealed class CuttingUnitOfWork(IUnitOfWork inner, ApplicationDbContext db, CutBeforeCommit cut) : IUnitOfWork
        {
            public Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> work,
                CommitPolicy policy, CancellationToken cancellationToken)
                where TResult : Result =>
                inner.ExecuteInTransactionAsync(async ct =>
                {
                    var result = await work(ct);
                    if (policy.Commits(result)) await cut.CutIfArmedAsync(db, ct);
                    return result;
                }, policy, cancellationToken);
        }
    }

    /// <summary>
    /// Anota cada intento del consumidor de <see cref="NotifyAccountRecovery"/>. En el primero deja pasar el COMMIT de la
    /// marca a la base, descarta su respuesta y, cuando una conexión directa ve la marca confirmada, corta todas las
    /// conexiones: el commit quedó hecho y el consumidor ve la red caída, como cuando la respuesta se pierde.
    /// </summary>
    private sealed class NoticeAttempts(TcpFaultProxy proxy, Func<Guid, Task<bool>> committed) : DbTransactionInterceptor
    {
        private static readonly AsyncLocal<bool> InFirstAttempt = new();
        private readonly ConcurrentQueue<TaskCompletionSource<Attempt>> _waiting = new();
        private readonly ConcurrentQueue<Attempt> _done = new();
        private readonly object _gate = new();
        private int _calls;

        /// <summary>El próximo intento terminado, en orden.</summary>
        public Task<Attempt> Next
        {
            get
            {
                lock (_gate)
                {
                    if (_done.TryDequeue(out var done)) return Task.FromResult(done);
                    var waiter = new TaskCompletionSource<Attempt>(TaskCreationOptions.RunContinuationsAsynchronously);
                    _waiting.Enqueue(waiter);
                    return waiter.Task;
                }
            }
        }

        public void Replace(IServiceCollection services)
        {
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(this));
            services.Replace(ServiceDescriptor.Scoped<IQueuedMessageConsumer<NotifyAccountRecovery>>(provider =>
                new Recording(provider.GetRequiredService<IAccountRecoveryNoticeService>(), this)));
        }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (InFirstAttempt.Value && eventData.Context is { } context
                && context.ChangeTracker.Entries<AccountRecoveryNotice>().FirstOrDefault() is { } notice)
            {
                InFirstAttempt.Value = false;
                proxy.HoldResponses = true;
                var noticeId = notice.Entity.Id;
                _ = Task.Run(async () =>
                {
                    // Corta recién cuando el COMMIT llegó a la base: con un plazo fijo, un CI lento cortaba antes y deshacía la marca.
                    var deadline = Stopwatch.StartNew();
                    while (!await committed(noticeId) && deadline.Elapsed < TimeSpan.FromSeconds(30))
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(50), CancellationToken.None);
                    }

                    proxy.CutAll();
                    proxy.HoldResponses = false;
                }, CancellationToken.None);
            }

            return ValueTask.FromResult(result);
        }

        private void Record(Attempt attempt)
        {
            lock (_gate)
            {
                if (_waiting.TryDequeue(out var waiter)) waiter.TrySetResult(attempt);
                else _done.Enqueue(attempt);
            }
        }

        private sealed class Recording(IAccountRecoveryNoticeService inner, NoticeAttempts attempts)
            : IQueuedMessageConsumer<NotifyAccountRecovery>
        {
            public async Task<Result> ConsumeAsync(NotifyAccountRecovery message, CancellationToken ct)
            {
                InFirstAttempt.Value = Interlocked.Increment(ref attempts._calls) == 1;
                try
                {
                    var result = await inner.ConsumeAsync(message, ct);
                    attempts.Record(new Attempt(result, null));
                    return result;
                }
                catch (Exception exception)
                {
                    attempts.Record(new Attempt(null, exception.GetType().Name));
                    throw;
                }
            }

            public Task GiveUpAsync(NotifyAccountRecovery message, CancellationToken ct) => inner.GiveUpAsync(message, ct);
        }
    }

    private sealed record Attempt(Result? Result, string? Failure);
}
