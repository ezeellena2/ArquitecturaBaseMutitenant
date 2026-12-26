using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Enmienda 2026-12-08 a ADR 0076 (B3, KAN-472): prohíbe trabajos recurrentes (<see cref="IScheduledJob"/>) con frecuencia
/// por minuto o sub-minuto. El camino primario se despierta por evento o disparo agendado en RabbitMQ y Hangfire queda solo
/// para redes de seguridad espaciadas (mínimo 5 minutos entre corridas) y mantenimientos periódicos.
/// </summary>
public sealed class ScheduledJobFrequencyArchitectureTests
{
    private const int MinimumIntervalMinutes = 5;

    private static readonly Assembly[] ProductionAssemblies =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Domain"),
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    [Fact]
    public void Every_scheduled_job_maintains_at_least_five_minutes_between_runs()
    {
        var jobTypes = JobTypes();

        Assert.NotEmpty(jobTypes);

        var violations = jobTypes
            .Select(InspectJobType)
            .OfType<string>()
            .ToArray();

        Assert.Empty(violations);
    }

    /// <summary>
    /// Mover un horario cambia cuánto queda guardado lo vencido o cuánto tarda un aviso: se cambia a la vez en el código y en la tabla que
    /// lo explica.
    /// </summary>
    [Fact]
    public void The_documented_calendar_is_the_one_in_the_code()
    {
        var documented = File.ReadLines(Path.Combine(SolutionRoot.FullPath, "docs", "architecture", "trabajos-de-fondo.md"))
            .SkipWhile(static line => !line.StartsWith("## 3. ", StringComparison.Ordinal)).Skip(1)
            .TakeWhile(static line => !line.StartsWith("## ", StringComparison.Ordinal))
            .Select(static line => line.Split('|', StringSplitOptions.TrimEntries))
            .Where(static cells => cells.Length > 3 && cells[1].StartsWith('`'))
            .Select(static cells => $"{cells[1].Trim('`')} · {cells[2].Trim('`')}");
        var coded = JobTypes().Select(static type => $"{ReadStatic(type, nameof(IScheduledJob.Id))} · {ReadStatic(type, nameof(IScheduledJob.Cron))}");

        Assert.Equal(coded.Order(StringComparer.Ordinal), documented.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Detector_rejects_every_minute_and_sub_minute_crons_and_accepts_spaced_crons()
    {
        Assert.NotNull(InspectCron("probe.every-minute", "* * * * *"));
        Assert.NotNull(InspectCron("probe.step-one", "*/1 * * * *"));
        Assert.NotNull(InspectCron("probe.full-range", "0-59 * * * *"));
        Assert.NotNull(InspectCron("probe.wrap-around", "0,59 * * * *"));
        Assert.NotNull(InspectCron("probe.sub-minute-six-fields", "*/30 * * * * *"));

        Assert.Null(InspectCron("probe.every-five", "*/5 * * * *"));
        Assert.Null(InspectCron("probe.every-fifteen", "*/15 * * * *"));
        Assert.Null(InspectCron("probe.offset-fifteen", "2,17,32,47 * * * *"));
        Assert.Null(InspectCron("probe.hourly", "35 * * * *"));
        Assert.Null(InspectCron("probe.daily", "30 3 * * *"));
    }

    private static Type[] JobTypes() =>
    [
        .. ProductionAssemblies
            .SelectMany(static assembly => assembly.GetTypes())
            .Where(static type => type is { IsClass: true, IsAbstract: false }
                && !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
                && typeof(IScheduledJob).IsAssignableFrom(type))
            .OrderBy(static type => type.FullName, StringComparer.Ordinal),
    ];

    private static string? ReadStatic(Type jobType, string property) =>
        jobType.GetProperty(property, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as string;

    private static string? InspectJobType(Type jobType)
    {
        var id = ReadStatic(jobType, nameof(IScheduledJob.Id)) ?? jobType.FullName ?? jobType.Name;
        if (ReadStatic(jobType, nameof(IScheduledJob.Cron)) is not { } cron || string.IsNullOrWhiteSpace(cron))
        {
            return $"{jobType.FullName} ({id}): missing static Cron expression.";
        }

        var violation = InspectCron(id, cron);
        return violation is null ? null : $"{jobType.FullName} -> {violation}";
    }

    private static string? InspectCron(string id, string cron)
    {
        var fields = cron.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != 5)
        {
            return $"{id} ('{cron}'): expected a 5-field cron expression (sub-minute 6-field crons are forbidden).";
        }

        if (!TryExpandField(fields[0], 0, 59, out var minutes)
            || !TryExpandField(fields[1], 0, 23, out var hours))
        {
            return $"{id} ('{cron}'): invalid minute or hour field.";
        }

        // Construye todos los minutos del día (0..1439) en los que podría disparar cuando día/mes/día-de-semana coinciden.
        var matchingMinutesOfDay = new List<int>(hours.Count * minutes.Count);
        foreach (var hour in hours)
        {
            foreach (var minute in minutes)
            {
                matchingMinutesOfDay.Add((hour * 60) + minute);
            }
        }

        matchingMinutesOfDay.Sort();
        if (matchingMinutesOfDay.Count <= 1)
        {
            return null;
        }

        var minGap = int.MaxValue;
        for (var index = 1; index < matchingMinutesOfDay.Count; index++)
        {
            minGap = Math.Min(minGap, matchingMinutesOfDay[index] - matchingMinutesOfDay[index - 1]);
        }

        var wrapAroundGap = (1440 - matchingMinutesOfDay[^1]) + matchingMinutesOfDay[0];
        minGap = Math.Min(minGap, wrapAroundGap);

        return minGap < MinimumIntervalMinutes
            ? $"{id} ('{cron}'): minimum interval is {minGap} min (< {MinimumIntervalMinutes} min)."
            : null;
    }

    private static bool TryExpandField(string field, int min, int max, out SortedSet<int> values)
    {
        values = [];
        foreach (var segment in field.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!TryExpandSegment(segment, min, max, values))
            {
                return false;
            }
        }

        return values.Count > 0;
    }

    private static bool TryExpandSegment(string segment, int min, int max, SortedSet<int> values)
    {
        var stepParts = segment.Split('/');
        if (stepParts.Length > 2)
        {
            return false;
        }

        var step = 1;
        if (stepParts.Length == 2
            && (!int.TryParse(stepParts[1], NumberStyles.None, CultureInfo.InvariantCulture, out step) || step < 1))
        {
            return false;
        }

        int rangeStart;
        int rangeEnd;
        var rangeToken = stepParts[0];
        if (rangeToken == "*")
        {
            rangeStart = min;
            rangeEnd = max;
        }
        else if (rangeToken.Contains('-', StringComparison.Ordinal))
        {
            var bounds = rangeToken.Split('-');
            if (bounds.Length != 2
                || !int.TryParse(bounds[0], NumberStyles.None, CultureInfo.InvariantCulture, out rangeStart)
                || !int.TryParse(bounds[1], NumberStyles.None, CultureInfo.InvariantCulture, out rangeEnd)
                || rangeStart < min
                || rangeEnd > max
                || rangeStart > rangeEnd)
            {
                return false;
            }
        }
        else
        {
            if (!int.TryParse(rangeToken, NumberStyles.None, CultureInfo.InvariantCulture, out rangeStart)
                || rangeStart < min
                || rangeStart > max)
            {
                return false;
            }

            rangeEnd = stepParts.Length == 2 ? max : rangeStart;
        }

        for (var value = rangeStart; value <= rangeEnd; value += step)
        {
            values.Add(value);
        }

        return true;
    }
}
