using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Consultas del operador sobre trabajos. Solo el detalle técnico identifica colas y contratos.</summary>
internal sealed class PlatformJobReadSource(IPlatformScheduledJobService jobs, IPlatformStuckWorkService work, IPlatformJobScheduleService schedules,
    TimeProvider clock) : IReadCapabilitySource
{
    internal const string Detail = "platform_job";
    private const string List = "platform_jobs";
    private const string Preview = "platform_job_preview";
    private const string Stuck = "platform_stuck_work";
    private const string Technical = "platform_queues";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(List, 1, Access.Platform, [PlatformPermissions.Jobs.Read], null, [new("attention", "boolean")])
        {
            Exposure = CapabilityExposure.PlatformWithoutPeople,
            Routes = ["GET api/platform/scheduled-jobs"],
            Screen = "platform.jobs",
        },
        new(Detail, 1, Access.Platform, [PlatformPermissions.Jobs.Read], null,
            [new("jobId", "string", true) { TextLimit = 128 }, new("number", "integer") { IntegerLimit = int.MaxValue }])
        {
            Exposure = CapabilityExposure.PlatformWithoutPeople,
            Routes = ["GET api/platform/scheduled-jobs/{id}", "GET api/platform/scheduled-jobs/runs"],
            Screen = "platform.jobs.detail",
        },
        new(Preview, 1, Access.Platform, [PlatformPermissions.Jobs.Read], null,
            [new("jobId", "string", true) { TextLimit = 128 },
                CapabilityParameter.Array("days", new("day", "integer", true) { IntegerLimit = 7 }, 7),
                new("timeOfDay", "string", true) { TextLimit = 8 }, new("timeZoneId", "string", true) { TextLimit = 128 }])
        {
            Exposure = CapabilityExposure.PlatformWithoutPeople,
            Routes = ["GET api/platform/scheduled-jobs/{id}/next-runs"],
            Screen = "platform.jobs.detail",
        },
        new(Stuck, 1, Access.Platform, [PlatformPermissions.Jobs.Read], null,
            [new("attention", "boolean"), new("function", "string")])
        {
            Exposure = CapabilityExposure.PlatformWithoutPeople,
            Routes = ["GET api/platform/stuck-work"],
            Screen = "platform.jobs.stuck",
        },
        new(Technical, 1, Access.Platform, [PlatformPermissions.Jobs.Read], null, [])
        {
            Exposure = CapabilityExposure.PlatformWithoutPeople,
            Routes = ["GET api/platform/stuck-work/technical"],
            Screen = "platform.jobs.technical",
        },
    ];

    public Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        return capability.Key switch
        {
            List => ListAsync(arguments.Flag("attention"), cancellationToken),
            Detail => DetailAsync(arguments.Text("jobId")!, arguments.Number("number", 0), cancellationToken),
            Preview => PreviewAsync(arguments, cancellationToken),
            Stuck => StuckAsync(arguments.Flag("attention"), arguments.Text("function"), cancellationToken),
            Technical => TechnicalAsync(cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(capability)),
        };
    }

    private async Task<Result<CapabilityData>> ListAsync(bool? attention, CancellationToken ct)
    {
        var result = await jobs.ListAsync(ct);
        if (result.IsFailure) return result.Error;
        var items = result.Value.Jobs.Where(row => attention is null || row.NeedsAttention == attention)
            .Select(row => new
            {
                JobId = row.Id,
                row.Name,
                row.Purpose,
                Function = row.Function.Name,
                row.State,
                row.ReasonText,
                row.NeedsAttention,
                row.Meanwhile,
                row.NextStep,
                LastRun = Execution(row.LastRun),
                row.LastExecutionAtUtc,
                row.LastCompletedAtUtc,
                row.FailuresLast30Days,
                row.PartialLast30Days,
                row.NextRunAtUtc,
                row.Policy?.Mode,
                row.Policy?.PausedUntilUtc,
            }).ToArray();
        return Project(new { result.Value.ObservedAtUtc, Total = items.Length, Items = items });
    }

    private async Task<Result<CapabilityData>> DetailAsync(string id, int number, CancellationToken ct)
    {
        var result = await jobs.FindAsync(id, ct);
        if (result.IsFailure) return result.Error;
        var job = result.Value;
        var runs = await jobs.RunsAsync(new ListScheduledJobRunsRequest(id, number == 0 ? null : number, null), ct);
        if (runs.IsFailure) return runs.Error;
        var history = runs.Value.Items.Select(run => new
        {
            run.Number,
            run.StartedAtUtc,
            run.FinishedAtUtc,
            run.Outcome,
            run.ReasonText,
            run.ResultText,
            run.FailedScopes,
            run.Affected,
            run.Unit,
            run.HasPendingWork,
            run.LimitReached,
            run.FailedScopesLimitReached,
        }).ToArray();
        return Project(new
        {
            ObservedAtUtc = clock.GetUtcNow().UtcDateTime,
            Total = history.Length,
            job.Name,
            job.Purpose,
            Function = job.Function.Name,
            job.State,
            job.ReasonText,
            job.NeedsAttention,
            job.Meanwhile,
            job.NextStep,
            LastRun = Execution(job.LastRun),
            job.LastExecutionAtUtc,
            job.LastCompletedAtUtc,
            job.FailuresLast30Days,
            job.PartialLast30Days,
            job.NextRunAtUtc,
            job.Editable,
            job.Policy?.Mode,
            job.Policy?.PausedUntilUtc,
            job.Policy?.Warning,
            job.Policy?.RunWarning,
            History = history,
            runs.Value.HasMore,
        });
    }

    // Calcular un horario no lo guarda: para eso el operador abre la ficha, escribe el motivo y pone su segundo factor.
    private async Task<Result<CapabilityData>> PreviewAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var days = arguments.Items("days", item => item.GetInt32()) ?? [];
        if (!TimeOnly.TryParseExact(arguments.Text("timeOfDay"), ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return FieldErrors.Validation("timeOfDay", ValidationTexts.JobTimeInvalid);
        var result = await schedules.PreviewAsync(arguments.Text("jobId")!, new JobScheduleInput(
            days.Length == 0 ? JobScheduleKind.Daily : JobScheduleKind.Weekly, days, time, arguments.Text("timeZoneId")), ct);
        return result.IsFailure ? result.Error : Project(new { ObservedAtUtc = clock.GetUtcNow().UtcDateTime, result.Value.NextRunsUtc });
    }

    private async Task<Result<CapabilityData>> StuckAsync(bool? attention, string? function, CancellationToken ct)
    {
        var result = await work.ListAsync(ct);
        if (result.IsFailure) return result.Error;
        var view = result.Value;
        var items = view.Functions.Where(row => (attention is null || row.NeedsAttention == attention)
            && (function is null || function == row.Key || string.Equals(row.Name, function, StringComparison.OrdinalIgnoreCase)))
            .Select(row => new
            {
                row.Name,
                row.Includes,
                row.Measurement,
                row.State,
                row.NeedsAttention,
                row.Noticed,
                row.SinceUtc,
                row.Items,
                row.Unit,
                row.LimitReached,
                row.Organizations,
                row.People,
                row.Meanwhile,
                row.NextStep,
                row.Breakdown,
                row.PeopleLimitReached,
                row.OrganizationsLimitReached,
            }).ToArray();
        return Project(new { view.ObservedAtUtc, Total = items.Length, Items = items, view.Older, view.LimitReached });
    }

    private async Task<Result<CapabilityData>> TechnicalAsync(CancellationToken ct)
    {
        var result = await work.TechnicalAsync(ct);
        if (result.IsFailure) return result.Error;
        var view = result.Value;
        return Project(new
        {
            view.ObservedAtUtc,
            Total = view.Queues.Count,
            view.PublisherConnected,
            view.Queues,
            view.Messages,
            view.Older,
            view.LimitReached,
        });
    }

    private static object? Execution(JobExecutionResponse? run) => run is null ? null : new
    {
        run.Number,
        run.StartedAtUtc,
        run.FinishedAtUtc,
        run.Outcome,
        run.ReasonText,
        run.ResultText,
        run.FailedScopes,
        run.Affected,
        run.Unit,
        run.HasPendingWork,
        run.LimitReached,
        run.FailedScopesLimitReached,
    };

    private static CapabilityValue<T> Project<T>(T data) where T : notnull =>
        CapabilityValue.Of(data, new CapabilityAssistantProjection(data, []));
}
