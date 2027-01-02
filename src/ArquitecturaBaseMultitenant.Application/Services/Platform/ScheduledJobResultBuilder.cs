using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Explica el resultado en el idioma del operador, con la unidad del trabajo y los mismos topes que los datos publicados.</summary>
internal sealed class ScheduledJobResultBuilder(DisplayFormatter formatter, DisplayFormatContext context)
{
    public string? ScheduleReason(ScheduledJobCalendarRow time, DateTime nowUtc, bool unscheduled = false)
    {
        if (WorkStatePolicy.MissedStartUtc(time, nowUtc) is { } missedUtc)
            return Format(Common("Reason.NotStarted"), formatter.FormatTime(missedUtc, context));
        return time.NextRunAtUtc is null && !unscheduled ? Common("Reason.NotScheduled") : null;
    }

    public JobExecutionResponse Execution(ScheduledJobDefinitionRow job, ScheduledJobRunRow run, bool locked)
    {
        var interrupted = run.Outcome == JobRunOutcome.Running && !locked;
        var reason = interrupted ? JobRunReason.Interrupted : run.Reason;
        var outcome = interrupted ? WorkState.Failed : WorkStatePolicy.Outcome(run.Outcome);
        var explanation = reason switch
        {
            JobRunReason.Interrupted when run.FinishedAtUtc is null => Common("Reason.UnrecordedEnd"),
            null when outcome == WorkState.Partial && run.HasPendingWork => Common("Reason.Retained"),
            null => null,
            _ => job.Texts.GetString($"Jobs.Reason.{reason}", CultureInfo.CurrentUICulture) ?? Common($"Reason.{reason}")
        };
        var unit = run.Affected.HasValue ? Text(job, run.Affected == 1 ? "UnitOne" : "Unit") : null;
        var row = new JobExecutionResponse(run.Number, run.StartedAtUtc, run.FinishedAtUtc, outcome, reason, explanation,
            run.FailedScopes is { } failed ? Math.Min(failed, WorkStatePolicy.Limit) : null,
            run.Affected is { } affected ? Math.Min(affected, WorkStatePolicy.Limit) : null, unit, run.HasPendingWork,
            run.Affected > WorkStatePolicy.Limit, run.FailedScopes > WorkStatePolicy.Limit);
        return row with { ResultText = ResultText(job, row) };
    }

    private string? ResultText(ScheduledJobDefinitionRow job, JobExecutionResponse row)
    {
        var parts = new List<string>();
        if (row.FailedScopes is > 0 and var failed)
        {
            var field = row.Reason == JobRunReason.HandOverFailed ? "HandOverFailed" : "Failed";
            if (failed == 1) field += "One";
            var template = Text(job, field) ?? Common(failed == 1 ? "Result.FailedOne" : "Result.Failed");
            parts.Add(Format(template, Count(failed, row.FailedScopesLimitReached)));
        }
        else if (row.ReasonText is not null)
        {
            parts.Add(row.ReasonText);
        }

        if (row.Affected is { } affected)
        {
            var template = ActionText(job, row, affected);
            parts.Add(Format(template, Count(affected, row.LimitReached), row.Unit!));
        }
        if (row.HasPendingWork && row.Reason == JobRunReason.ScopesFailed) parts.Add(Common("Result.Pending"));
        return parts.Count == 0 ? null : string.Join(' ', parts);
    }

    private static string ActionText(ScheduledJobDefinitionRow job, JobExecutionResponse row, long affected)
    {
        if (row.Reason is JobRunReason.ProcessingDisabled or JobRunReason.KeyRingMismatch or JobRunReason.HandOverFailed)
        {
            var field = affected > 0 ? "HandOver" : row.FailedScopes > 0 ? "HandOverNone" : "HandOverZero";
            return Text(job, field)!;
        }
        if (affected == 0) return Text(job, "Zero")!;
        if (row.FailedScopes > 0 && Text(job, "OtherResult") is { } partial) return partial;
        return Text(job, "Result")!;
    }

    private string Count(long count, bool exceeded)
    {
        var number = formatter.FormatDecimal(count, 0, context);
        return exceeded ? Format(Common("Result.MoreThan"), number) : number;
    }

    private string Format(string text, params object[] args) => DisplayFormatter.FormatResource(text, context.Profile, args);

    public static string? Text(ScheduledJobDefinitionRow job, string field) =>
        job.Texts.GetString($"Job.{job.Id}.{field}", CultureInfo.CurrentUICulture);

    private static string Common(string field) =>
        WorkTexts.ResourceManager.GetString($"Jobs.{field}", CultureInfo.CurrentUICulture)!;
}
