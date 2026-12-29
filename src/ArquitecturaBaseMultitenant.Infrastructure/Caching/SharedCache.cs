using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// La única puerta a la caché compartida (ADR 0052). Para accesos lee de PostgreSQL las generaciones
/// (reutilizando dentro del alcance de un mismo pedido HTTP una única lectura agrupada sin caché L1 de datos, KAN-470);
/// con ellas y la versión del esquema arma la clave física. Un miss carga desde un scope propio y vuelve a leer las
/// generaciones directo de PostgreSQL: si cambiaron en el medio, el sobre lleva las nuevas y quien lo pidió lo descarta.
/// Un <see cref="JsonException"/> al deserializar el sobre entre versiones se trata como miss borrando la clave física.
/// Contra la estampida (KAN-679): dentro de una copia, HybridCache junta en una sola carga los pedidos que encuentran vacía la
/// misma clave (entre copias, a lo sumo una carga por copia), y cada entrada vence con un poco de azar, así las que se
/// llenaron juntas no vencen todas en el mismo instante.
/// </summary>
internal sealed class SharedCache(
    HybridCache cache,
    IServiceScopeFactory scopes,
    CacheMetrics metrics,
    IHttpContextAccessor? httpContextAccessor = null) : IRequestCacheGenerations
{
    internal const int SchemaVersion = 1;
    private const string SchemaPrefix = "v1";
    private const string TenantIdClaim = "tenant_id";
    private const int Attempts = 3;
    private static readonly object RequestGenerationsKey = new();
    private static readonly AsyncLocal<Authorization?> CurrentAuthorization = new();
    private string? _database;

    internal async Task<TValue> GetOrLoadAsync<TState, TValue>(
        CacheEntry entry,
        TState state,
        Func<IServiceProvider, TState, CancellationToken, Task<TValue>> load,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(load);
        var options = new HybridCacheEntryOptions
        {
            Expiration = Spread(entry.Expiration),
            // Redis es la única caché: ninguna instancia guarda una copia propia que otra no pueda invalidar.
            Flags = HybridCacheEntryFlags.DisableLocalCache,
        };
        var common = entry.Tags.Length == 1 && CacheKeys.InvalidatedBy(entry.Tags[0]).Contains(entry.Key, StringComparer.Ordinal);
        string[] versioned = common ? [] : [CacheTags.Database, .. entry.Tags];
        var httpContext = httpContextAccessor?.HttpContext;
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var generations = common
                ? await DatabaseAsync(cancellationToken)
                : await VersionsAsync(httpContext, versioned, attempt, cancellationToken);
            var key = Key(entry, generations);
            var fill = new Fill<TState, TValue>(versioned, generations, state, load);

            CacheEnvelope<TValue> envelope;
            try
            {
                envelope = await cache.GetOrCreateInOwnScopeAsync(
                    key,
                    scopes,
                    fill,
                    Fill<TState, TValue>.LoadAsync,
                    options,
                    entry.Tags,
                    cancellationToken,
                    shouldCache: entry.CacheNull ? null : fill.ShouldCacheNonNull);
            }
            catch (JsonException) when (!fill.EnteredLoad)
            {
                metrics.Fallback();
                await cache.RemoveAsync(key, cancellationToken);
                continue;
            }

            if (fill.Matches(envelope))
            {
                metrics.Read(fill.Loaded);
                return envelope.Value;
            }

            ClearRequestGenerations(httpContext);
            await cache.RemoveAsync(key, cancellationToken);
        }

        metrics.DirectRead();
        using var _ = CacheReadScope.Enter();
        await using var direct = scopes.CreateAsyncScope();
        return await load(direct.ServiceProvider, state, cancellationToken);
    }

    /// <summary>Lo que se acorta al azar, como mucho, el vencimiento de cada entrada (KAN-679).</summary>
    internal const double ExpirationSpread = 0.1;

    /// <summary>
    /// El vencimiento acortado al azar hasta <see cref="ExpirationSpread"/>: nunca dura más que lo declarado, y las entradas
    /// que se llenaron juntas no vencen juntas.
    /// </summary>
    internal static TimeSpan Spread(TimeSpan expiration) =>
        expiration * (1 - (RandomNumberGenerator.GetInt32(0, 1001) / 1000d * ExpirationSpread));

    /// <summary>La clave física, sin el prefijo de la aplicación y el ambiente que agrega Redis.</summary>
    internal static string Key(CacheEntry entry, string generations) =>
        Key(entry.Key, generations);

    internal static string Key(string logicalKey, string generations) =>
        SchemaPrefix + ":" + logicalKey + ":g" + generations;

    private async Task<string> DatabaseAsync(CancellationToken ct)
    {
        if (Volatile.Read(ref _database) is { } known) return known;
        var identity = await ReadFreshGenerationsInOwnScopeAsync([CacheTags.Database], ct);
        return Interlocked.CompareExchange(ref _database, identity, null) ?? identity;
    }

    IDisposable? IRequestCacheGenerations.BeginAuthorization(Guid userId, Guid? tenantId)
    {
        if (httpContextAccessor?.HttpContext is not null || CurrentAuthorization.Value is { Active: true }) return null;
        return CurrentAuthorization.Value = new Authorization(userId, tenantId);
    }

    private sealed class Authorization(Guid userId, Guid? tenantId) : IDisposable
    {
        internal bool Active { get; private set; } = true;
        internal RequestGenerationMemo Memo { get; } = new();
        internal string[] Prefetch(string[] required) => BuildPrefetchTagSet(userId, tenantId, required);

        public void Dispose()
        {
            Active = false;
            CurrentAuthorization.Value = null;
        }
    }

    private Task<string> VersionsAsync(HttpContext? http, string[] tags, int attempt, CancellationToken ct)
    {
        if (attempt == 0)
        {
            if (http is not null) return ReadRequestScopedGenerationsAsync(http, tags, ct);
            if (CurrentAuthorization.Value is { Active: true } decision)
                return ReadGroupedAsync(decision.Memo, tags, () => decision.Prefetch(tags), ct);
        }

        return ReadFreshGenerationsInOwnScopeAsync(tags, ct);
    }

    void IRequestCacheGenerations.RefreshOnNextRead() => ClearRequestGenerations(httpContextAccessor?.HttpContext);

    /// <summary>Descarta las generaciones agrupadas del pedido HTTP actual cuando la propia petición confirma cambios.</summary>
    internal static void ClearRequestGenerations(HttpContext? httpContext)
    {
        httpContext?.Items.Remove(RequestGenerationsKey);
        CurrentAuthorization.Value?.Dispose();
    }

    private async Task<string> ReadRequestScopedGenerationsAsync(
        HttpContext httpContext,
        string[] requiredTags,
        CancellationToken cancellationToken)
    {
        RequestGenerationMemo memo;
        lock (httpContext.Items)
        {
            if (!httpContext.Items.TryGetValue(RequestGenerationsKey, out var existing)
                || existing is not RequestGenerationMemo current)
            {
                current = new RequestGenerationMemo();
                httpContext.Items[RequestGenerationsKey] = current;
            }

            memo = current;
        }

        return await ReadGroupedAsync(memo, requiredTags, () => BuildPrefetchTagSet(httpContext, requiredTags), cancellationToken);
    }

    private Task<string> ReadGroupedAsync(RequestGenerationMemo memo, string[] requiredTags, Func<string[]> prefetch,
        CancellationToken cancellationToken) =>
        ReadMemoizedAsync(memo, requiredTags,
            () => memo.Prefetched
                ? [.. requiredTags.Where(tag => !memo.Versions.ContainsKey(tag)).Distinct(StringComparer.Ordinal)]
                : prefetch(),
            toFetch => PopulateMemoAsync(memo, toFetch, cancellationToken),
            cancellationToken);

    /// <summary>
    /// Espera la carga en curso del pedido o arranca otra con lo que falta. Una carga terminada nunca cuenta como en curso:
    /// si termina sincrónica, su <c>finally</c> limpia <see cref="RequestGenerationMemo.InFlight"/> antes de volver, y
    /// guardarla después dejaba el memo con una tarea terminada que nadie reemplazaba (un bucle sin fin en la lectura
    /// siguiente con otros tags).
    /// </summary>
    internal static async Task<string> ReadMemoizedAsync(
        RequestGenerationMemo memo,
        string[] requiredTags,
        Func<string[]> nextFetch,
        Func<string[], Task> load,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            Task wait;
            lock (memo.Sync)
            {
                if (requiredTags.All(memo.Versions.ContainsKey))
                {
                    return CacheKeyFormat.Generations([.. requiredTags.Select(tag => memo.Versions[tag])]);
                }

                if (memo.InFlight is { IsCompleted: false } inFlight)
                {
                    wait = inFlight;
                }
                else
                {
                    var started = load(nextFetch());
                    memo.InFlight = started.IsCompleted ? null : started;
                    wait = started;
                }
            }

            await wait.WaitAsync(cancellationToken);
        }
    }

    private async Task PopulateMemoAsync(
        RequestGenerationMemo memo,
        string[] toFetch,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            using var _ = CacheReadScope.Enter();
            var loaded = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().CacheTagVersions
                .AsNoTracking()
                .Where(version => toFetch.Contains(version.Tag))
                .ToDictionaryAsync(version => version.Tag, version => version.Generation, StringComparer.Ordinal, cancellationToken);

            lock (memo.Sync)
            {
                foreach (var tag in toFetch)
                {
                    memo.Versions[tag] = loaded.GetValueOrDefault(tag);
                }

                memo.Prefetched = true;
            }
        }
        finally
        {
            lock (memo.Sync)
            {
                memo.InFlight = null;
            }
        }
    }

    private static string[] BuildPrefetchTagSet(HttpContext httpContext, string[] requiredTags)
    {
        var user = httpContext.User;
        if (user.Identity?.IsAuthenticated != true) return BuildPrefetchTagSet(Guid.Empty, null, requiredTags);
        var userIdText = user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        Guid.TryParse(userIdText, CultureInfo.InvariantCulture, out var userId);
        Guid.TryParse(user.FindFirstValue(TenantIdClaim), CultureInfo.InvariantCulture, out var tenantId);
        return BuildPrefetchTagSet(userId, tenantId, requiredTags);
    }

    private static string[] BuildPrefetchTagSet(Guid userId, Guid? tenant, string[] requiredTags)
    {
        var tags = new HashSet<string>(requiredTags, StringComparer.Ordinal)
        {
            CacheTags.Database, CacheTags.PlatformConfiguration, CacheTags.PublicSites, CacheTags.LegalDocuments,
        };
        if (userId != Guid.Empty)
        {
            tags.Add(CacheTags.Account(userId));
            tags.Add(CacheTags.LegalAcceptances(userId));
        }

        if (tenant is { } tenantId && tenantId != Guid.Empty)
        {
            tags.Add(CacheTags.Organization(tenantId));
            tags.Add(CacheTags.Members(tenantId));
            tags.Add(CacheTags.Roles(tenantId));
            tags.Add(CacheTags.Assignments(tenantId));
            tags.Add(CacheTags.Companies(tenantId));
            tags.Add(CacheTags.Features(tenantId));
            tags.Add(CacheTags.Brand(tenantId));
        }

        return [.. tags];
    }

    private async Task<string> ReadFreshGenerationsInOwnScopeAsync(string[] tags, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await ReadGenerationsAsync(scope.ServiceProvider, tags, cancellationToken);
    }

    private static async Task<string> ReadGenerationsAsync(
        IServiceProvider services,
        string[] tags,
        CancellationToken cancellationToken)
    {
        using var _ = CacheReadScope.Enter();
        var versions = await services.GetRequiredService<ApplicationDbContext>().CacheTagVersions.AsNoTracking()
            .Where(version => tags.Contains(version.Tag))
            .ToDictionaryAsync(version => version.Tag, version => version.Generation, StringComparer.Ordinal, cancellationToken);
        return CacheKeyFormat.Generations([.. tags.Select(tag => versions.GetValueOrDefault(tag))]);
    }

    internal sealed class RequestGenerationMemo
    {
        public Lock Sync { get; } = new();

        public Task? InFlight { get; set; }

        public Dictionary<string, long> Versions { get; } = new(StringComparer.Ordinal);

        public bool Prefetched { get; set; }
    }

    /// <summary>La carga de un miss, con lo que necesita para comprobar después las generaciones.</summary>
    private sealed class Fill<TState, TValue>(
        string[] tags,
        string expected,
        TState state,
        Func<IServiceProvider, TState, CancellationToken, Task<TValue>> load)
    {
        private string[] Tags { get; } = tags;
        private string Expected { get; } = expected;

        private TState State { get; } = state;

        private Func<IServiceProvider, TState, CancellationToken, Task<TValue>> Load { get; } = load;

        internal bool EnteredLoad { get; private set; }

        internal bool Loaded { get; private set; }

        internal bool Matches(CacheEnvelope<TValue> envelope) =>
            envelope is { SchemaVersion: SchemaVersion }
            && string.Equals(envelope.Generations, Expected, StringComparison.Ordinal);

        internal bool ShouldCacheNonNull(CacheEnvelope<TValue> envelope) =>
            Matches(envelope) && envelope.Value is not null;

        internal static async Task<CacheEnvelope<TValue>> LoadAsync(
            IServiceProvider services,
            Fill<TState, TValue> fill,
            CancellationToken cancellationToken)
        {
            fill.EnteredLoad = true;
            var value = await fill.Load(services, fill.State, cancellationToken);
            var generations = fill.Tags.Length == 0 ? fill.Expected
                : await ReadGenerationsAsync(services, fill.Tags, cancellationToken);
            fill.Loaded = true;
            return new CacheEnvelope<TValue>(SchemaVersion, generations, value);
        }
    }
}
