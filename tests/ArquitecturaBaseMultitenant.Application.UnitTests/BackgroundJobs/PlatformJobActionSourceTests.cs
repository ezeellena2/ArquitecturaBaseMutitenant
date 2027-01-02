using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.BackgroundJobs;

/// <summary>B11: el Asistente prepara un horario que la pantalla puede guardar, y nada que quede escondido o que el trabajo no admita.</summary>
public sealed class PlatformJobActionSourceTests
{
    private const string Counters = "rate-limit.counter-cleanup";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_change_shows_before_and_after_and_expires_with_the_version()
    {
        var source = Source(version: 3);
        var resolved = await source.ResolveAsync(Draft(source, ("days", "7"), ("timeOfDay", "04:00")), Ct);
        Assert.True(resolved.IsSuccess, resolved.IsFailure ? resolved.Error.Code : null);
        var review = (await source.ReviewAsync(resolved.Value, Ct)).Value;
        Assert.Equal(Counters, review.Target!.Detail);
        Assert.Equal([("days", "todos los días", "domingo"), ("timeOfDay", "03:30", "04:00")],
            review.Values.Select(value => (value.Field, value.Before!, value.Label!)));
        Assert.True((await source.ValidateAsync(resolved.Value, Ct)).IsSuccess);
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await Source(version: 4).ValidateAsync(resolved.Value, Ct)).Error);
    }

    [Theory]
    [InlineData("mode", "disabled", true)]
    [InlineData("mode", "paused", false)]
    [InlineData("mode", "3", false)]
    [InlineData("days", "1,2,3,4,5,6,7", true)]
    [InlineData("days", "1,1", false)]
    [InlineData("days", "8", false)]
    [InlineData("timeOfDay", "25:00", false)]
    [InlineData("timeZoneId", "Mars/Base", false)]
    public async Task Only_what_the_screen_can_save_is_prepared(string field, string value, bool accepted)
    {
        var source = Source();
        Assert.Equal(accepted, (await source.ResolveAsync(Draft(source, (field, value)), Ct)).IsSuccess);
    }

    [Fact]
    public async Task A_schedule_hidden_by_the_mode_and_a_protected_job_are_rejected()
    {
        var source = Source();
        Assert.True((await source.ResolveAsync(Draft(source, ("mode", "manual"), ("timeOfDay", "04:00")), Ct)).IsFailure);
        Assert.True((await source.ResolveAsync(Draft(source, ("mode", "manual")) with { Target = "Protegido" }, Ct)).IsFailure);
    }

    private static AssistantActionDraft Draft(PlatformJobActionSource source, params (string Field, string Value)[] values) =>
        new(source.Definitions.Single(), "limpieza de limites de uso",
            [.. values.Select(value => new AssistantActionInput(value.Field, JsonSerializer.SerializeToElement(value.Value)))]);

    private static PlatformJobActionSource Source(int version = 1)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("es-AR");
        var schedule = new JobScheduleResponse(JobScheduleKind.Daily, null, null, new TimeOnly(3, 30), "UTC");
        ScheduledJobResponse Job(string id, string name, bool editable) => new(id, name, "", new JobFunctionResponse("x", "x"), schedule,
            WorkState.Completed, false, "", "", null, null, null, 0, null, editable, null)
        {
            Policy = editable ? new(ScheduledJobMode.Automatic, schedule, [ScheduledJobMode.Automatic, ScheduledJobMode.Manual, ScheduledJobMode.Disabled],
                null, version, null, "", "") : null,
        };
        return new(InterfaceStub.Of<IPlatformScheduledJobService>(new()
        {
            [nameof(IPlatformScheduledJobService.ListAsync)] = _ => Task.FromResult(Result.Success(new ScheduledJobsResponse(DateTime.UnixEpoch, 0, null,
                [Job(Counters, "Limpieza de límites de uso", true), Job("protected", "Protegido", false)]))),
        }), InterfaceStub.Of<IPlatformJobScheduleService>(new()
        {
            [nameof(IPlatformJobScheduleService.PreviewAsync)] = args => Task.FromResult(((JobScheduleInput)args[1]!).TimeZoneId == "UTC"
                ? Result.Success(new NextScheduledRunsResponse([])) : Result.Failure<NextScheduledRunsResponse>(ScheduledJobErrors.NotFound)),
        }));
    }
}
