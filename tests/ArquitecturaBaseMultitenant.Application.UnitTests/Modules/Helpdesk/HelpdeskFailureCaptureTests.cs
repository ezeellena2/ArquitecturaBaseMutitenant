using System.Data.Common;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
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

    [Theory]
    [InlineData("wrapped")]
    [InlineData("aggregate")]
    [InlineData("cancelled")]
    [InlineData("excluded-root")]
    public void The_server_exception_event_excludes_the_whole_chain_before_capturing_a_single_safe_failure(string cause)
    {
        using var provider = Provider();
        var logger = provider.CreateLogger(Category);
        var ordinary = new InvalidOperationException(Private);
        Exception failure = cause switch
        {
            "wrapped" => new InvalidOperationException(Private, new DatabaseFailure()),
            "aggregate" => new AggregateException(Private, ordinary, new DatabaseFailure()),
            "cancelled" => new InvalidOperationException(Private, new OperationCanceledException()),
            "excluded-root" => new OperationCanceledException(Private, ordinary),
            _ => throw new ArgumentOutOfRangeException(nameof(cause)),
        };

        ExceptionLog.Write(logger, Private, failure);
        Assert.False(queue.TryRead(out _));
        Assert.Equal(0, queue.Dropped);

        ExceptionLog.Write(logger, Private, ordinary);
        var captured = Read();
        Assert.Equal(103, captured.EventId);
        Assert.Equal(typeof(InvalidOperationException).FullName, captured.ExceptionType);
        Assert.DoesNotContain(Private, JsonSerializer.Serialize(captured));
        Assert.False(queue.TryRead(out _));
    }

    [Fact]
    public void An_unverified_103_with_a_registered_type_name_cannot_create_an_incident()
    {
        using var provider = Provider();
        var logger = provider.CreateLogger(Category);
        KeyValuePair<string, object?>[] fields = [new("ExceptionType", nameof(InvalidOperationException))];
        logger.Log(LogLevel.Error, new EventId(103, "LogFailure"), fields, null, (_, _) => Private);
        Assert.False(queue.TryRead(out _));
        Assert.Equal(0, queue.Dropped);
    }

    [Fact]
    public void A_reentrant_copy_of_the_same_103_fields_cannot_borrow_the_original_event_identity()
    {
        using var provider = Provider();
        var target = provider.CreateLogger(Category);
        ExceptionLog.Write(new ReentrantLogger(target), "Process", new InvalidOperationException(Private));

        Assert.Equal(typeof(InvalidOperationException).FullName, Read().ExceptionType);
        Assert.False(queue.TryRead(out _));
        Assert.Equal(0, queue.Dropped);
    }

    /// <summary>Reenvía el evento auténtico y una copia de sus campos mientras sigue en curso la misma llamada.</summary>
    private sealed class ReentrantLogger(ILogger target) : ILogger
    {
        public bool IsEnabled(LogLevel logLevel) => target.IsEnabled(logLevel);
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => target.BeginScope(state);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Assert.Null(exception);
            Assert.Equal(LogLevel.Error, logLevel);
            Assert.Equal(103, eventId.Id);
            Assert.Equal("LogFailure", eventId.Name);
            var fields = Assert.IsAssignableFrom<IReadOnlyList<KeyValuePair<string, object?>>>(state);
            Assert.Equal(4, fields.Count);
            var copy = fields.ToArray();
            Assert.True(ExceptionLog.IsStandalone(state, typeof(InvalidOperationException)));
            Assert.False(ExceptionLog.IsStandalone(state, typeof(FormatException)));
            Assert.False(ExceptionLog.IsStandalone(copy, typeof(InvalidOperationException)));
            var values = copy.ToDictionary(pair => pair.Key, pair => Assert.IsType<string>(pair.Value), StringComparer.Ordinal);
            Assert.Equal("Process", values["Operation"]);
            Assert.Equal(nameof(InvalidOperationException), values["ExceptionType"]);
            Assert.Empty(values["StackTrace"]);
            Assert.Equal("Failed {Operation}: {ExceptionType}\n{StackTrace}", values["{OriginalFormat}"]);
            var message = formatter(state, exception);
            Assert.Equal("Failed Process: InvalidOperationException\n", message);
            target.Log(logLevel, eventId, copy, null, (_, _) => message);
            target.Log(logLevel, eventId, state, exception, formatter);
        }
    }

    [Fact]
    public void An_aggregate_preserves_each_safe_log_event_in_order_without_leaking_capture_context()
    {
        var logger = new FakeLogger<HelpdeskFailureCaptureTests>();
        var failure = new AggregateException(Private, new InvalidOperationException(Private), new DatabaseFailure());
        ExceptionLog.Write(logger, "Process", failure);

        var records = logger.Collector.GetSnapshot();
        Assert.Collection(records,
            entry => Assert.StartsWith("Failed Process: AggregateException", entry.Message, StringComparison.Ordinal),
            entry => Assert.StartsWith("Failed Process: InvalidOperationException", entry.Message, StringComparison.Ordinal),
            entry => Assert.StartsWith("Failed Process: DatabaseFailure", entry.Message, StringComparison.Ordinal));
        Assert.All(records, entry =>
        {
            Assert.Equal(103, entry.Id.Id);
            Assert.Equal(LogLevel.Error, entry.Level);
            Assert.Null(entry.Exception);
            Assert.DoesNotContain(Private, entry.Message);
        });
        using var provider = Provider();
        ExceptionLog.Write(provider.CreateLogger(Category), "Process", new InvalidOperationException(Private));
        Assert.Equal(typeof(InvalidOperationException).FullName, Read().ExceptionType);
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
            typeof(QueuedMessageRunner).FullName!,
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
        new(queue, clock, [typeof(TimeProvider), typeof(HelpdeskFailureQueue), typeof(QueuedMessageRunner)], () => origin,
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
