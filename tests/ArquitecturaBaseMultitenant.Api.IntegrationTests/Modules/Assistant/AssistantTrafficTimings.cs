using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Builder;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

// Solo en la prueba explícita. Las tres APIs comparten reloj de proceso. No se captura texto ni parámetros SQL.
internal sealed class AssistantTrafficTimings : IDisposable
{
    private readonly Stopwatch _timer = Stopwatch.StartNew();
    private readonly ConcurrentQueue<string> _events = new();
    private readonly AsyncLocal<Phase?> _current = new();
    private readonly ActivityListener _listener;
    private long _start;
    private Window? _window;
    private readonly AsyncLocal<HttpPhase?> _http = new();
    private int _legal;
    private int _permissions;
    private TimeSpan _paused;
    private TimeSpan _cpu;
    private long _allocated;

    internal AssistantTrafficTimings()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Npgsql",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                var phase = _current.Value;
                if (Volatile.Read(ref _window) is { } window)
                {
                    var sql = activity.GetTagItem("db.statement") ?? activity.GetTagItem("db.query.text");
                    window.Record(phase?.Name ?? _http.Value?.Name ?? "sin-fase", sql as string);
                }
                if (phase is null) return;
                phase.Sql.Enqueue(activity.Duration.TotalMilliseconds);
                if ((activity.GetTagItem("db.statement") ?? activity.GetTagItem("db.query.text")) is string command)
                {
                    Interlocked.Increment(ref phase.TaggedCommands);
                    phase.Categories.AddOrUpdate(Category(command), 1, (_, n) => n + 1);
                }
            },
        };
        ActivitySource.AddActivityListener(_listener);
    }

    // Sólo se conservan categorías fijas. Una sentencia con varias tablas cuenta una sola vez.
    private static string Category(string sql)
    {
        if (sql.Contains("set_config('app.tenant_id'", StringComparison.Ordinal)) return "sesion";
        if (sql.Contains("AssistantNoticeAcceptances", StringComparison.Ordinal)) return "aviso";
        if (sql.Contains("LegalDocument", StringComparison.Ordinal) || sql.Contains("LegalAcceptances", StringComparison.Ordinal)) return "legales";
        if (sql.Contains("UserTenantAccesses", StringComparison.Ordinal) && sql.Contains("AspNetUsers", StringComparison.Ordinal)) return "acceso";
        if (sql.Contains("DeletionLeaseId", StringComparison.Ordinal)) return "privacidad";
        if (sql.Contains("AssistantTurnWorks", StringComparison.Ordinal)) return "trabajo";
        if (sql.Contains("AssistantTurns", StringComparison.Ordinal))
        {
            if (sql.Contains("AssistantDurableOperations", StringComparison.Ordinal)) return "turnoConVinculo";
            if (sql.Contains("SELECT EXISTS", StringComparison.OrdinalIgnoreCase)) return "existe";
            return "turno";
        }
        if (sql.Contains("AssistantDurableOperations", StringComparison.Ordinal)) return "vinculo";
        if (sql.Contains("AssistantConversations", StringComparison.Ordinal)) return "conversacion";
        if (sql.Contains("AssistantMessages", StringComparison.Ordinal)) return "mensajes";
        if (sql.Contains("AssistantUsage", StringComparison.Ordinal)) return "uso";
        if (sql.Contains("AssistantAttachments", StringComparison.Ordinal)) return "adjunto";
        if (sql.Contains("AssistantConversationActivities", StringComparison.Ordinal)) return "actividad";
        if (sql.Contains("Idempotenc", StringComparison.Ordinal)) return "idempotencia";
        if (sql.Contains("pg_advisory", StringComparison.Ordinal)) return "lock";
        if (sql.Contains("UserTenantAccesses", StringComparison.Ordinal)) return "membresia";
        if (sql.Contains("AspNetUsers", StringComparison.Ordinal)) return "cuenta";
        if (sql.Contains("\"Tenants\"", StringComparison.Ordinal)) return "organizacion";
        if (sql.Contains("CacheTagVersions", StringComparison.Ordinal)) return "versiones";
        if (sql.Contains("AssistantBinding", StringComparison.Ordinal)) return "vinculo";
        if (sql.Contains("dispatch.", StringComparison.Ordinal)) return "transporte";
        if (sql.Contains("wolverine", StringComparison.OrdinalIgnoreCase)) return "wolverine";
        if (sql.Contains("Assistant", StringComparison.Ordinal)) return "otroIA";
        if (sql.StartsWith("BEGIN", StringComparison.OrdinalIgnoreCase)) return "inicio";
        if (sql.StartsWith("COMMIT", StringComparison.OrdinalIgnoreCase)) return "commit";
        if (sql.Contains("OpenIddictTokens", StringComparison.Ordinal)) return "token";
        return "otros";
    }

    internal void Configure(IWebHostBuilder builder, string copy, bool traceHttp = false) =>
        builder.ConfigureTestServices(services =>
        {
            if (traceHttp)
            {
                services.AddSingleton<IStartupFilter>(new HttpScope(this));
                var queue = services.Single(d => d.ServiceType == typeof(IAssistantTurnQueueService));
                services.Remove(queue);
                services.AddScoped<IAssistantTurnQueueService>(sp =>
                    new QueueReader((IAssistantTurnQueueService)ActivatorUtilities.CreateInstance(sp, queue.ImplementationType!), this));
            }
            services.AddSingleton<ILoggerProvider>(new TimingLogger(this, copy));
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(new Connections(this)));
            var original = services.Single(d => d.ServiceType == typeof(IAssistantTurnNotifier));
            services.Remove(original);
            services.AddSingleton<IAssistantTurnNotifier>(sp =>
                new TimedNotifier((IAssistantTurnNotifier)original.ImplementationFactory!(sp), this));
        });

    internal void Start(string scenario, bool complete = false)
    {
        if (complete)
        {
            using var process = Process.GetCurrentProcess();
            _cpu = process.TotalProcessorTime;
            _allocated = GC.GetTotalAllocatedBytes();
            Volatile.Write(ref _window, new Window(scenario));
        }
        Interlocked.Exchange(ref _legal, 0);
        Interlocked.Exchange(ref _permissions, 0);
        _paused = GC.GetTotalPauseDuration();
        _start = _timer.ElapsedMilliseconds;
        Mark(scenario);
    }

    internal void CheckCoverage()
    {
        var window = Interlocked.Exchange(ref _window, null);
        Assert.NotNull(window);
        // Es el proceso del test completo con sus tres hosts, incluidos los contadores.
        using var process = Process.GetCurrentProcess();
        var allocated = GC.GetTotalAllocatedBytes() - _allocated;
        Mark($"proceso cpu_ms={(process.TotalProcessorTime - _cpu).TotalMilliseconds:F0} asignados_bytes={allocated}");
        window.Report();
    }

    // La suscripción abre la entrega. El mismo pedido continúa después de cada evento SSE.
    private sealed class HttpPhase
    {
        internal string Name { get; set; } = "HTTP-stream";
    }

    private sealed class HttpScope(AssistantTrafficTimings probe) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, invoke) =>
            {
                probe._http.Value = new HttpPhase();
                try { await invoke(context); }
                finally { probe._http.Value = null; }
            });
            next(app);
        };
    }

    private sealed class QueueReader(IAssistantTurnQueueService inner, AssistantTrafficTimings probe) : IAssistantTurnQueueService
    {
        public async Task<Result<AssistantQueueEventResponse?>> ReadAsync(Guid turnId, CancellationToken ct)
        {
            var window = Volatile.Read(ref probe._window);
            if (window is null) return await inner.ReadAsync(turnId, ct);
            var previous = probe._current.Value;
            probe._current.Value = new Phase("posicion", previous);
            try
            {
                var read = await inner.ReadAsync(turnId, ct);
                if (read.IsSuccess && read.Value is null) Interlocked.Increment(ref window.NotPending);
                return read;
            }
            finally { probe._current.Value = previous; }
        }
    }

    private sealed class Window(string scenario)
    {
        private readonly Dictionary<(string Phase, string Category), int> _counts = new();
        private readonly Lock _gate = new();
        private bool _closed;
        internal int NotPending;

        internal void Record(string phase, string? command)
        {
            var key = (phase, command is null ? "sin-etiqueta" : Category(command));
            lock (_gate)
            {
                if (_closed) return;
                _counts[key] = _counts.GetValueOrDefault(key) + 1;
            }
        }

        internal void Report()
        {
            // Un callback del listener puede haber tomado la ventana justo antes de recibir done.
            lock (_gate) _closed = true;
            var entries = _counts.ToArray();
            var output = TestContext.Current.TestOutputHelper;
            foreach (var group in entries.GroupBy(e => e.Key.Phase).OrderBy(g => g.Key))
                output?.WriteLine($"FASE {scenario} {group.Key} n={group.Sum(e => e.Value)} " +
                    string.Join(" ", group.OrderBy(e => e.Key.Category).Select(e => $"{e.Key.Category}={e.Value}")));
            var total = entries.Sum(e => e.Value);
            var attributed = entries.Where(e => e.Key.Phase != "sin-fase").Sum(e => e.Value);
            output?.WriteLine($"CLIENTE {scenario} n={total} con_fase={attributed} sin_pendiente={NotPending}");
            if (scenario == "pausa-12s") Assert.Contains(entries, e => e.Key.Phase == "AssistantTurnHeartbeat");
            // La cantidad de lotes varía si varios eventos llegan juntos. Controlamos el costo por lote.
            int Count(string category) => _counts.GetValueOrDefault(("entrega", category));
            var batches = Count("privacidad");
            Assert.True(batches > 0);
            Assert.Equal(batches, Count("turnoConVinculo"));
            Assert.Equal(batches, Count("existe"));
            Assert.Equal(2 * batches, Count("acceso"));
            Assert.Equal(2 * batches, Count("aviso"));
            Assert.Equal(0, Count("vinculo") + Count("turno") + Count("actividad"));
            Assert.Equal(7 * batches + Count("conversacion"), Count("sesion"));
            Assert.InRange(Count("conversacion"), 0, 1);
            Assert.Contains(entries, e => e.Key is ("posicion", "turno"));
            Assert.Contains(entries, e => e.Key.Phase == "AssistantTurnClaim");
        }
    }

    internal void Finish(int sent) =>
        Mark($"fin enviados={sent} legales={_legal} permisos={_permissions} gc_ms={(GC.GetTotalPauseDuration() - _paused).TotalMilliseconds:F2}");

    internal void Mark(string label) => _events.Enqueue($"{_timer.ElapsedMilliseconds - _start} ms {label}");

    internal void Report()
    {
        foreach (var entry in _events) TestContext.Current.TestOutputHelper?.WriteLine(entry);
    }

    public void Dispose() => _listener.Dispose();

    private sealed class Phase(string operation, Phase? outer)
    {
        internal string Name => operation;
        internal Phase? Outer => outer;
        internal Stopwatch Clock { get; } = Stopwatch.StartNew();
        internal ConcurrentQueue<double> Sql { get; } = new();
        internal ConcurrentQueue<double> Opens { get; } = new();
        internal int Legal;
        internal int Permissions;
        internal int TaggedCommands;
        internal ConcurrentDictionary<string, int> Categories { get; } = new();
        internal double Notify { get; set; }
    }

    private sealed class TimingLogger(AssistantTrafficTimings probe, string copy) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level == LogLevel.Information;

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (id.Id is not (100 or 101 or 102) || state is not IEnumerable<KeyValuePair<string, object?>> data) return;
            if (data.FirstOrDefault(pair => pair.Key == "Operation").Value is not string operation) return;
            if (id.Id == 101 && operation == "GetPendingLegalDocuments") Interlocked.Increment(ref probe._legal);
            if (id.Id == 101 && operation == "GetBusinessPermissions") Interlocked.Increment(ref probe._permissions);
            if (id.Id == 101 && probe._current.Value is { } current)
            {
                if (operation == "GetPendingLegalDocuments") Interlocked.Increment(ref current.Legal);
                if (operation == "GetBusinessPermissions") Interlocked.Increment(ref current.Permissions);
            }
            if (operation is not ("AssistantConversationSend" or "AssistantTurnClaim" or "AssistantTurnBeginCall"
                or "AssistantTurnCheckpoint" or "AssistantTurnComplete" or "ExecuteAssistantTurn"
                or "AssistantTurnBeginTitle" or "AssistantTurnFinishTitle" or "AssistantTurnHeartbeat")) return;
            if (id.Id == 100)
            {
                probe._current.Value = new Phase(operation, probe._current.Value);
                return;
            }
            if (probe._current.Value is not { } phase || phase.Name != operation) return;
            probe._current.Value = phase.Outer;
            if (operation == "AssistantTurnClaim")
                probe.Mark("toma " + string.Join(" ", phase.Categories.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")));
            probe.Mark($"{copy} {operation} total={phase.Clock.ElapsedMilliseconds} " +
                $"sql={phase.Sql.Count}/{phase.Sql.Sum():F2} max={phase.Sql.DefaultIfEmpty().Max():F2} " +
                $"comandos={phase.TaggedCommands} legales={phase.Legal} permisos={phase.Permissions} " +
                $"open={phase.Opens.Count}/{phase.Opens.Sum():F2} notify={phase.Notify:F2}");
        }
    }

    private sealed class Connections(AssistantTrafficTimings probe) : DbConnectionInterceptor
    {
        public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            probe._current.Value?.Opens.Enqueue(eventData.Duration.TotalMilliseconds);
            return Task.CompletedTask;
        }
    }

    private sealed class TimedNotifier(IAssistantTurnNotifier inner, AssistantTrafficTimings probe) : IAssistantTurnNotifier
    {
        public async Task NotifyUpdatedAsync(Guid turnId, CancellationToken ct)
        {
            var elapsed = Stopwatch.StartNew();
            await inner.NotifyUpdatedAsync(turnId, ct);
            if (probe._current.Value is { } phase) phase.Notify += elapsed.Elapsed.TotalMilliseconds;
        }

        public Task NotifyStopAsync(Guid turnId, CancellationToken ct) => inner.NotifyStopAsync(turnId, ct);

        public Task<IAssistantTurnSignalSubscription> SubscribeUpdatesAsync(Guid turnId, CancellationToken ct)
        {
            if (probe._http.Value is { } phase) phase.Name = "entrega";
            return inner.SubscribeUpdatesAsync(turnId, ct);
        }

        public Task<IAssistantTurnSignalSubscription> SubscribeStopAsync(Guid turnId, CancellationToken ct) =>
            inner.SubscribeStopAsync(turnId, ct);
    }
}
