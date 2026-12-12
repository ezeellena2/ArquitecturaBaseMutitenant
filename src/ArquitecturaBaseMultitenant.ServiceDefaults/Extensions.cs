using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

// Basado en la plantilla aspire-servicedefaults 13.5.4: https://aka.ms/aspire/service-defaults
/// <summary>
/// Comparte descubrimiento, resiliencia, health checks y telemetría entre los servicios Aspire.
/// Los endpoints de salud separan disponibilidad general de vida del proceso.
/// </summary>
public static class Extensions
{
    private const string HealthEndpointPath = "/health";
    private const string AlivenessEndpointPath = "/alive";
    private const string WolverineMeter = "Wolverine:ArquitecturaBaseMultitenant";
    private static readonly string[] LiveTags = ["live"];

    /// <summary>El ambiente del arnés de integración.</summary>
    private const string TestingEnvironment = "Testing";

    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureOpenTelemetry();

        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            // ADR 0077 §4 (KAN-458): sin StandardResilienceHandler ni CircuitBreaker global sobre clientes externos; cada
            // cliente saliente declara su perfil en ExternalHttpClientExtensions, sin loggers crudos ni reintentos en POST.
            http.AddServiceDiscovery();
        });

        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        // Fuera de Development y Testing, la consola escribe una línea JSON por log con sus scopes (N10): el traceId y la
        // ruta que pone ASP.NET Core en cada pedido, y los ids de la persona y de la organización de
        // Api/RequestContext/RequestLogScopeMiddleware. Así el código que ve la persona en un error se encuentra en los
        // logs aunque no haya exportador.
        if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment(TestingEnvironment))
        {
            builder.Logging.AddJsonConsole(console =>
            {
                console.IncludeScopes = true;
                console.UseUtcTimestamp = true;
                console.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
            });
        }

        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    // Aciertos, misses, lecturas directas y caídas de la caché compartida (ADR 0052).
                    .AddMeter("ArquitecturaBaseMultitenant.Cache")
                    // Enviados y descartados de la cola, por canal (ADR 0066).
                    .AddMeter("ArquitecturaBaseMultitenant.Messaging")
                    .AddMeter("ArquitecturaBaseMultitenant.Integrations")
                    .AddMeter(WolverineMeter)
                    .AddView(instrument => instrument.Meter.Name == WolverineMeter
                        ? new MetricStreamConfiguration { ExcludedTagKeys = ["tenant.id"] }
                        : null)
                    // Los ejemplares guardarían los atributos excluidos por la vista (ADR 0076 §9).
                    .SetExemplarFilter(ExemplarFilterType.AlwaysOff);
            })
            .WithTracing(tracing =>
            {
                tracing.AddSource(builder.Environment.ApplicationName)
                    .AddSource("Wolverine")
                    .AddAspNetCoreInstrumentation(options =>
                        options.Filter = context =>
                            !context.Request.Path.StartsWithSegments(HealthEndpointPath)
                            && !context.Request.Path.StartsWithSegments(AlivenessEndpointPath))
                    .AddHttpClientInstrumentation()
                    // Spans de cada comando SQL, dentro de la traza del request que los provocó.
                    .AddNpgsql();
            });

        builder.AddOpenTelemetryExporters();

        return builder;
    }

    private static TBuilder AddOpenTelemetryExporters<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        var useOtlpExporter = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

        if (useOtlpExporter)
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        return builder;
    }

    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), LiveTags);

        return builder;
    }

    // En todos los entornos: los probes del orquestador los consultan en producción, que es donde importan. La
    // respuesta por defecto es una sola palabra ("Healthy"/"Unhealthy"), sin el detalle de cada check: no cuenta
    // qué dependencias tiene la aplicación ni por qué falló.
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Readiness: corre todos los checks registrados (base de datos, caché y módulos). El resultado HTTP de
        // /health se guarda 2 s por instancia del host (backend.md §17), sin cachear HealthCheckService directo, y la
        // actualización que comparten los sondeos tiene un tope de 5 s.
        var timeProvider = app.Services.GetService<TimeProvider>() ?? TimeProvider.System;
        var readinessCache = new ReadinessEndpointCache(timeProvider);
        var stoppingToken = app.Lifetime.ApplicationStopping;

        ((IEndpointRouteBuilder)app).Map(HealthEndpointPath, async context =>
        {
            var healthChecks = context.RequestServices.GetRequiredService<HealthCheckService>();
            var status = await readinessCache.GetStatusAsync(healthChecks, stoppingToken, context.RequestAborted);
            context.Response.StatusCode = status == HealthStatus.Unhealthy
                ? StatusCodes.Status503ServiceUnavailable
                : StatusCodes.Status200OK;
            context.Response.Headers.CacheControl = "no-store, no-cache";
            context.Response.Headers.Pragma = "no-cache";
            context.Response.Headers.Expires = "Thu, 01 Jan 1970 00:00:00 GMT";
            context.Response.ContentType = "text/plain";
            await context.Response.WriteAsync(status.ToString(), context.RequestAborted);
        }).WithDisplayName("Health checks");

        // Liveness: solo los checks con el tag "live", que no tocan dependencias externas. Responde si el proceso
        // sigue en pie; si esto falla, reiniciar el contenedor es la reacción correcta.
        app.MapHealthChecks(AlivenessEndpointPath, new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains("live")
        });

        return app;
    }

    private sealed class ReadinessEndpointCache(TimeProvider timeProvider)
    {
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(2);

        // Tope de la actualización compartida, que esperan todos los sondeos: un check que no responde (el anillo de la IA
        // con la base caída tarda de 15 a 30 s) no los deja colgados, y la copia sale del tráfico. Mayor que los 2 s del
        // sondeo de la base, para que ese responda solo con su resultado.
        private static readonly TimeSpan RefreshTimeout = TimeSpan.FromSeconds(5);
        private readonly Lock _gate = new();
        private CachedReadiness? _cached;
        private Task<CachedReadiness>? _inFlight;

        public async Task<HealthStatus> GetStatusAsync(
            HealthCheckService healthChecks,
            CancellationToken shutdownToken,
            CancellationToken requestAborted)
        {
            Task<CachedReadiness> pending;
            TaskCompletionSource<CachedReadiness>? refresh = null;
            lock (_gate)
            {
                if (_cached is { } current)
                {
                    var elapsed = timeProvider.GetElapsedTime(current.Timestamp);
                    if (elapsed >= TimeSpan.Zero && elapsed < CacheDuration)
                    {
                        return current.Status;
                    }
                }

                // La actualización queda publicada antes de arrancar, fuera del lock: si los checks terminan en el acto,
                // RefreshAsync la limpia después de publicarla, y el próximo sondeo vencido vuelve a preguntar en lugar de
                // quedarse con este resultado para siempre.
                if (_inFlight is null)
                {
                    refresh = new TaskCompletionSource<CachedReadiness>(TaskCreationOptions.RunContinuationsAsynchronously);
                    _inFlight = refresh.Task;
                }

                pending = _inFlight;
            }

            if (refresh is not null)
            {
                _ = RefreshAsync(healthChecks, refresh, shutdownToken);
            }

            var refreshed = await pending.WaitAsync(requestAborted).ConfigureAwait(false);
            return refreshed.Status;
        }

        // Nunca lanza: el resultado o la falla van a la actualización que esperan los sondeos.
        private async Task RefreshAsync(
            HealthCheckService healthChecks,
            TaskCompletionSource<CachedReadiness> refresh,
            CancellationToken shutdownToken)
        {
            try
            {
                var status = await CheckWithinTimeoutAsync(healthChecks, shutdownToken).ConfigureAwait(false);
                var updated = new CachedReadiness(status, timeProvider.GetTimestamp());
                lock (_gate)
                {
                    _cached = updated;
                    _inFlight = null;
                }

                refresh.TrySetResult(updated);
            }
            catch (Exception exception)
            {
                lock (_gate)
                {
                    _inFlight = null;
                }

                refresh.TrySetException(exception);
            }
        }

        // Pasado el tope responde Unhealthy y lo guarda como cualquier resultado; los checks que siguen corriendo reciben
        // la cancelación y terminan solos. El apagado de la app sí se propaga.
        private async Task<HealthStatus> CheckWithinTimeoutAsync(HealthCheckService healthChecks, CancellationToken shutdownToken)
        {
            using var timeout = new CancellationTokenSource(RefreshTimeout, timeProvider);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(shutdownToken, timeout.Token);
            var check = healthChecks.CheckHealthAsync(linked.Token);
            try
            {
                var report = await check.WaitAsync(linked.Token).ConfigureAwait(false);
                return report.Status;
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested && !shutdownToken.IsCancellationRequested)
            {
                _ = check.ContinueWith(
                    static abandoned => _ = abandoned.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                return HealthStatus.Unhealthy;
            }
        }

        private readonly record struct CachedReadiness(HealthStatus Status, long Timestamp);
    }
}
