using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Common;

/// <summary>
/// Comprueba los registros de inicio, duración y resultado de una operación. Exige informar errores con su
/// código estable sin registrar los datos del resultado.
/// </summary>
public sealed class OperationLogTests
{
    [Fact]
    public async Task Unexpected_failure_preserves_inner_types_and_stacks_without_messages()
    {
        var logger = new FakeLogger<OperationLogTests>();
        var clock = new FakeTimeProvider();
        await Assert.ThrowsAsync<InvalidOperationException>(() => OperationLog.RunAsync(logger, clock, "PrivateWork", ThrowPrivateFailure));
        var errors = logger.Collector.GetSnapshot().Where(record => record.Level == LogLevel.Error).ToArray();
        Assert.Contains(errors, record => record.Message.Contains(nameof(ArgumentException), StringComparison.Ordinal));
        Assert.Contains(errors, record => record.Message.Contains(nameof(ThrowPrivateFailure), StringComparison.Ordinal));
        Assert.All(errors, record => Assert.Null(record.Exception));
        Assert.DoesNotContain("secret-value", string.Join(' ', errors.Select(record => record.Message)));
    }

    private static Task<Result> ThrowPrivateFailure()
    {
        try { throw new ArgumentException("secret-value-inner"); }
        catch (ArgumentException inner) { throw new InvalidOperationException("secret-value-outer", inner); }
    }

    [Fact]
    public async Task Successful_operation_logs_start_and_elapsed_time_without_result_data()
    {
        var logger = new FakeLogger<OperationLogTests>();
        var clock = new FakeTimeProvider();
        const string privateEmail = "ana@example.com";

        var result = await OperationLog.RunAsync(logger, clock, "ReadProfile", () =>
        {
            clock.Advance(TimeSpan.FromMilliseconds(125));
            return Task.FromResult(Result.Success(privateEmail));
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(privateEmail, result.Value);
        var records = logger.Collector.GetSnapshot();
        Assert.Equal(["Handling ReadProfile", "Handled ReadProfile in 125 ms"],
            records.Select(record => record.Message));
        Assert.All(records, record => Assert.Equal(LogLevel.Information, record.Level));
        Assert.DoesNotContain(privateEmail, string.Join(' ', records.Select(record => record.Message)));
    }

    [Fact]
    public async Task Business_failure_logs_only_stable_error_code()
    {
        var logger = new FakeLogger<OperationLogTests>();
        var clock = new FakeTimeProvider();
        var error = Error.Validation("Users.Email.Invalid", "secret@example.com");

        var result = await OperationLog.RunAsync(logger, clock, "UpdateEmail",
            () => Task.FromResult(Result.Failure(error)));

        Assert.True(result.IsFailure);
        var records = logger.Collector.GetSnapshot();
        Assert.Equal(["Handling UpdateEmail", "Failed UpdateEmail: Users.Email.Invalid"],
            records.Select(record => record.Message));
        Assert.Equal(LogLevel.Warning, records[^1].Level);
        Assert.DoesNotContain("secret@example.com", string.Join(' ', records.Select(record => record.Message)));
    }

    [Fact]
    public async Task Exception_is_rethrown_without_logging_its_sensitive_message()
    {
        var logger = new FakeLogger<OperationLogTests>();
        var clock = new FakeTimeProvider();
        const string secret = "token=12345";

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            OperationLog.RunAsync<string>(logger, clock, "SendMessage",
                () => throw new InvalidOperationException(secret)));

        Assert.Equal(secret, thrown.Message);
        var records = logger.Collector.GetSnapshot();
        Assert.Equal("Handling SendMessage", records[0].Message);
        Assert.StartsWith("Failed SendMessage: InvalidOperationException", records[1].Message, StringComparison.Ordinal);
        Assert.Equal(LogLevel.Error, records[^1].Level);
        Assert.DoesNotContain(secret, string.Join(' ', records.Select(record => record.Message)));
    }

    [Fact]
    public async Task Cancellation_is_rethrown_without_error_event_103()
    {
        var logger = new FakeLogger<OperationLogTests>();
        var clock = new FakeTimeProvider();
        var cancellation = new OperationCanceledException();

        var thrown = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            OperationLog.RunAsync(logger, clock, "CancelledWork",
                () => Task.FromException<Result>(cancellation)));

        Assert.Same(cancellation, thrown);
        var records = logger.Collector.GetSnapshot();
        Assert.Equal(["Handling CancelledWork"], records.Select(record => record.Message));
        Assert.DoesNotContain(records, record => record.Level == LogLevel.Error || record.Id.Id == 103);
    }

    [Fact]
    public async Task Quiet_operation_emits_no_information_logs_on_success_but_preserves_failure_and_exception_logs()
    {
        var logger = new FakeLogger<OperationLogTests>();
        var clock = new FakeTimeProvider();

        var ok = await OperationLog.RunQuietAsync(logger, clock, "HotRead", () => Task.FromResult(Result.Success(42)));
        var value = await OperationLog.RunQuietValueAsync(logger, clock, "HotCheck", () => Task.FromResult(true));

        Assert.True(ok.IsSuccess);
        Assert.Equal(42, ok.Value);
        Assert.True(value);
        Assert.Empty(logger.Collector.GetSnapshot());

        var failed = await OperationLog.RunQuietAsync(logger, clock, "HotAdmit",
            () => Task.FromResult(Result.Failure(Error.TooManyRequests("Security.RateLimit.Exceeded", "limit"))));

        Assert.True(failed.IsFailure);
        var afterFailure = logger.Collector.GetSnapshot();
        var warning = Assert.Single(afterFailure);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Equal("Failed HotAdmit: Security.RateLimit.Exceeded", warning.Message);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            OperationLog.RunQuietAsync(logger, clock, "HotCrash", () => throw new InvalidOperationException("private-detail")));

        var afterCrash = logger.Collector.GetSnapshot();
        Assert.Contains(afterCrash, record => record.Level == LogLevel.Error
            && record.Message.StartsWith("Failed HotCrash: InvalidOperationException", StringComparison.Ordinal));
        Assert.DoesNotContain("private-detail", string.Join(' ', afterCrash.Select(record => record.Message)));
    }
}
