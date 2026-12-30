using System.Data.Common;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Errores sintéticos sin proveedor externo, base, procesador ni lectura del contenido del log.</summary>
public sealed class HelpdeskFailureCaptureTests
{
    private const string Private = "nombre@ejemplo.test";
    private static readonly string Category = typeof(TimeProvider).FullName!;
    private readonly FakeTimeProvider clock = new();
    private readonly HelpdeskFailureQueue queue = new();
    private HelpdeskFailureOrigin? origin = new(Guid.CreateVersion7(), "/requests/{id}");

    [Fact]
    public void The_server_exception_event_accepts_only_known_types_and_never_keeps_the_log_values()
    {
        using var provider = Provider();
        var logger = provider.CreateLogger(Category);
        ExceptionLog.Write(logger, Private, new DatabaseFailure());
        ExceptionLog.Write(logger, Private, new OperationCanceledException());
        ExceptionLog.Write(logger, Private, new FormatException(Private));
        Assert.False(queue.TryRead(out _));
        ExceptionLog.Write(logger, Private, new InvalidOperationException(Private));
        var failure = Read();
        Assert.Equal(typeof(InvalidOperationException).FullName, failure.ExceptionType);
        Assert.DoesNotContain(Private, JsonSerializer.Serialize(failure));
        Assert.False(queue.TryRead(out _));
    }

    [Fact]
    public void Only_the_scope_and_structural_metadata_survive_capture()
    {
        using var provider = Provider();
        var logger = provider.CreateLogger(Category);
        Emit(logger, new InvalidOperationException(Private));
        var a = Read();
        Assert.Equal(origin!.OrganizationId, a.Key.OrganizationId);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, a.OccurredAtUtc);
        Assert.Equal(typeof(InvalidOperationException).FullName, a.ExceptionType);
        Assert.Equal(Category, a.Category);
        Assert.Equal(42, a.EventId);
        Assert.Equal(64, a.Key.Fingerprint.Length);
        var json = JsonSerializer.Serialize(a);
        Assert.DoesNotContain(Private, json);
        Assert.DoesNotContain(origin.RouteTemplate!, json);

        clock.Advance(TimeSpan.FromHours(1));
        Emit(logger, new InvalidOperationException("different message"), LogLevel.Critical);
        Assert.Equal(a.Key, Read().Key);
        origin = origin with { RouteTemplate = "/another/{id}" };
        Emit(logger, new InvalidOperationException());
        Assert.NotEqual(a.Key, Read().Key);
        origin = origin with { RouteTemplate = "/requests/{id}" };
        Emit(logger, new ArgumentException());
        Assert.NotEqual(a.Key, Read().Key);
        Emit(logger, new InvalidOperationException(), code: 43);
        Assert.NotEqual(a.Key, Read().Key);
    }

    [Fact]
    public void The_same_logger_uses_the_current_scope_and_never_promotes_an_unknown_origin_to_platform()
    {
        using var provider = Provider();
        var logger = provider.CreateLogger(Category);
        Emit(logger);
        var first = Read().Key;
        origin = origin! with { OrganizationId = Guid.CreateVersion7() };
        Emit(logger);
        var second = Read().Key;
        origin = origin with { OrganizationId = null };
        Emit(logger);
        var platform = Read().Key;
        Assert.Null(platform.OrganizationId);
        Assert.Equal(3, new[] { first, second, platform }.Distinct().Count());
        Assert.Equal(first.Fingerprint, second.Fingerprint);
        origin = new(Guid.Empty, null);
        Emit(logger);
        origin = null;
        Emit(logger);
        Assert.False(queue.TryRead(out _));
    }

    [Fact]
    public void Infrastructure_support_and_non_errors_are_excluded_even_when_wrapped()
    {
        using var provider = Provider();
        foreach (var category in new[]
        {
            "Microsoft.EntityFrameworkCore.Database.Command", "Npgsql.Connection", "RabbitMQ.Client",
            "Hangfire.Server", "ArquitecturaBaseMultitenant.Infrastructure.Messaging.DispatchWire",
            typeof(HelpdeskFailureQueue).FullName!, Private,
        })
            Assert.False(provider.CreateLogger(category).IsEnabled(LogLevel.Error));
        var logger = provider.CreateLogger(Category);
        Emit(logger, level: LogLevel.Warning);
        Emit(logger, new InvalidOperationException(Private, new DatabaseFailure()));
        Emit(logger, new AggregateException(new FormatException(), new DatabaseFailure()));
        Emit(logger, new OperationCanceledException());
        Assert.False(queue.TryRead(out _));
        Assert.Equal(0, queue.Dropped);
        Emit(logger);
        Assert.Equal(Category, Read().Category);
    }

    [Fact]
    public async Task Processor_suppression_flows_across_await_and_nesting_but_not_to_an_unrelated_request()
    {
        using var provider = Provider();
        var logger = provider.CreateLogger(Category);
        async Task ProcessAsync()
        {
            using var outer = queue.Suppress();
            using (queue.Suppress()) Emit(logger);
            await Task.Yield();
            Emit(logger);
        }
        await ProcessAsync();
        Assert.False(queue.TryRead(out _));
        Emit(logger);
        Assert.Equal(Category, Read().Category);
    }

    [Fact]
    public void A_burst_never_waits_for_a_reader_and_counts_only_the_overflow()
    {
        using var provider = Provider();
        var logger = provider.CreateLogger(Category);
        const int extra = 37;
        Parallel.For(0, HelpdeskFailureQueue.Capacity + extra,
            new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken, MaxDegreeOfParallelism = 4 },
            _ => Emit(logger));
        Assert.Equal(extra, queue.Dropped);
        for (int i = 0; i < HelpdeskFailureQueue.Capacity; i++) Read();
        Assert.False(queue.TryRead(out _));
        Emit(logger);
        Read();
        Assert.Equal(extra, queue.Dropped);
    }

    [Fact]
    public void Faults_in_capture_do_not_escape_or_recursively_log_another_failure()
    {
        ILogger? logger = null;
        using var provider = new HelpdeskFailureLoggerProvider(queue, clock, [typeof(TimeProvider)], () =>
        {
            if (logger is { } nested)
            {
                logger = null;
                Emit(nested);
            }
            throw new InvalidOperationException(Private);
        });
        logger = provider.CreateLogger(Category);
        Emit(logger);
        Assert.Equal(1, queue.Dropped);
        Assert.False(queue.TryRead(out _));
    }

    private HelpdeskFailureLoggerProvider Provider() =>
        new(queue, clock, [typeof(TimeProvider), typeof(HelpdeskFailureQueue)], () => origin,
            [typeof(InvalidOperationException), typeof(DatabaseFailure), typeof(OperationCanceledException)]);

    private HelpdeskFailure Read()
    {
        Assert.True(queue.TryRead(out var failure));
        return failure;
    }

    private static void Emit(ILogger logger, Exception? error = null, LogLevel level = LogLevel.Error, int code = 42)
    {
        var state = new Dictionary<string, string> { ["Route"] = Private };
        logger.Log(level, new EventId(code, Private), state, error,
            (_, _) => throw new InvalidOperationException("The formatter must not run."));
    }

    private sealed class DatabaseFailure : DbException;
}
