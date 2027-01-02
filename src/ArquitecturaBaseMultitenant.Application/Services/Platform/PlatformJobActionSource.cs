using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// El cambio de horario que el Asistente le prepara a un operador (B11, ADR 0068). Trae solo lo que pidió, contra la versión que leyó.
/// El motivo, el fin exacto de una pausa y la confirmación quedan en la pantalla. Ejecutar un trabajo no se prepara: borra datos.
/// </summary>
internal sealed class PlatformJobActionSource(IPlatformScheduledJobService jobs, IPlatformJobScheduleService schedules)
    : IPlatformAssistantActionSource
{
    internal const string ActionKey = "jobs.reschedule@1";
    private const string TargetPath = "target";
    private const string Mode = "mode";
    private const string Days = "days";
    private const string Time = "timeOfDay";
    private const string Zone = "timeZoneId";
    private const string Pause = "pauseDays";
    // Volver a todos los días se pide con los siete.
    private const int WeekDays = 7;

    private static readonly AssistantActionDefinition Reschedule = new()
    {
        Id = "jobs.reschedule",
        Version = 1,
        Kind = AssistantActionKind.Edit,
        Requirement = AssistantActionRequirement.Platform(PlatformPermissions.Jobs.Manage),
        SaveRoute = "PUT api/platform/scheduled-jobs/{id}",
        Confirmation = AssistantActionConfirmation.Dialog,
        ConfirmIn = AssistantActionConfirmIn.Screen,
        Exposure = IPlatformAssistantActionSource.WebOnly,
        Screen = "platform.jobs.detail",
        Target = new("GET api/platform/scheduled-jobs/{id}"),
        Fields =
        [
            new() { Name = Mode, Type = AssistantActionFieldType.Text, MaxLength = 20 },
            new() { Name = Days, Type = AssistantActionFieldType.Text, MaxLength = 20 },
            new() { Name = Time, Type = AssistantActionFieldType.Text, MaxLength = 5 },
            new() { Name = Zone, Type = AssistantActionFieldType.Text, MaxLength = 100 },
            new() { Name = Pause, Type = AssistantActionFieldType.WholeNumber, Minimum = 1, Maximum = ScheduledJobPolicy.MaxPause.Days },
        ],
    };

    private static readonly IReadOnlyList<AssistantActionDefinition> Actions = [Reschedule];

    private sealed record Change(ScheduledJobMode Mode, JobScheduleInput Schedule);

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.TargetId is not null || draft.CompanyId is not null || !AssistantActionInputs.IsWritten(draft.Target))
            return AssistantActionInputs.Invalid(TargetPath, ScheduledJobErrors.NotFound.Code);
        var rows = await EditableAsync(cancellationToken);
        if (rows.IsFailure) return rows.Error;
        // Un trabajo que no se puede cambiar tampoco se prepara: la consulta ya dice por qué.
        if (AssistantActionInputs.Match(rows.Value, row => [row.Name, row.Id], draft.Target) is not { Doubt: null } match)
            return AssistantActionInputs.Invalid(TargetPath, ScheduledJobErrors.NotFound.Code);
        var change = await CheckAsync(match.Item, draft.Values, cancellationToken);
        if (change.IsFailure) return change.Error;
        return new AssistantActionResolution(Reschedule, TargetOf(match.Item.Id), (uint)match.Item.Policy!.Version,
            [.. draft.Values.Select(value => new AssistantActionResolvedValue(value.Field, value.Value, null, null))])
        { NeedsScreen = true };
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var found = await FindAsync(resolution.TargetId, cancellationToken);
        if (found.IsFailure) return found.Error;
        var policy = found.Value.Policy!;
        return new AssistantActionReview(new(TargetOf(found.Value.Id), found.Value.Name, (uint)policy.Version, found.Value.Id),
            [.. resolution.Values.Select(value => new AssistantActionValueView(value.Field, value.Written, Shown(value.Field, value.Written), null)
            {
                Before = Before(value.Field, policy),
            })])
        { NeedsScreen = true };
    }

    public async Task<Result> ValidateAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var found = await FindAsync(resolution.TargetId, cancellationToken);
        if (found.IsFailure) return AssistantActionInputs.Invalid(TargetPath, found.Error.Code);
        if ((uint)found.Value.Policy!.Version != resolution.BaseVersion) return RequestErrors.ConcurrencyConflict;
        var change = await CheckAsync(found.Value,
            [.. resolution.Values.Select(value => new AssistantActionInput(value.Field, value.Written))], cancellationToken);
        return change.IsFailure ? change.Error : Result.Success();
    }

    /// <summary>La propuesta guarda un Guid y un trabajo se nombra con su clave: el destino sale de ella y no cambia entre copias.</summary>
    internal static Guid TargetOf(string jobId) => new(SHA256.HashData(Encoding.UTF8.GetBytes(jobId)).AsSpan(0, 16));

    private async Task<Result<IReadOnlyList<ScheduledJobResponse>>> EditableAsync(CancellationToken ct)
    {
        var list = await jobs.ListAsync(ct);
        return list.IsFailure ? list.Error
            : Result.Success<IReadOnlyList<ScheduledJobResponse>>([.. list.Value.Jobs.Where(job => job.Policy is not null)]);
    }

    private async Task<Result<ScheduledJobResponse>> FindAsync(Guid? targetId, CancellationToken ct)
    {
        var rows = await EditableAsync(ct);
        if (rows.IsFailure) return rows.Error;
        return rows.Value.SingleOrDefault(job => TargetOf(job.Id) == targetId) is { } found ? found : ScheduledJobErrors.NotFound;
    }

    private async Task<Result<Change>> CheckAsync(ScheduledJobResponse job, IReadOnlyList<AssistantActionInput> inputs, CancellationToken ct)
    {
        if (inputs.Count == 0) return Invalid(Mode);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in inputs)
            if (Reschedule.Fields.SingleOrDefault(field => field.Name == input.Field) is not { } known || !seen.Add(known.Name) || !known.Accepts(input.Value))
                return Invalid(input.Field);

        var values = inputs.ToDictionary(input => input.Field, input => input.Value, StringComparer.Ordinal);
        var policy = job.Policy!;
        var mode = policy.Mode;
        if (values.TryGetValue(Mode, out var written) && !TryMode(written.GetString(), out mode) || !policy.AllowedModes.Contains(mode))
            return Invalid(Mode);
        if ((mode == ScheduledJobMode.Paused) != values.ContainsKey(Pause)) return Invalid(Pause);
        // La pantalla no muestra el horario de un trabajo frenado: cambiarlo ahí pasaría sin verse.
        if (mode != ScheduledJobMode.Automatic && seen.FirstOrDefault(field => field is Days or Time or Zone) is { } hidden) return Invalid(hidden);

        IReadOnlyList<int> days = policy.Schedule.Days;
        if (values.TryGetValue(Days, out var list) && !TryDays(list.GetString()!, out days)) return Invalid(Days);
        var time = policy.Schedule.TimeOfDay;
        if (values.TryGetValue(Time, out var hour))
        {
            if (!TimeOnly.TryParseExact(hour.GetString(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return Invalid(Time);
            time = parsed;
        }
        var zone = values.TryGetValue(Zone, out var id) ? id.GetString() : policy.Schedule.TimeZoneId;
        var schedule = new JobScheduleInput(days.Count == 0 ? JobScheduleKind.Daily : JobScheduleKind.Weekly, days, time, zone);
        // Con los días y la hora ya leídos, lo único que puede rechazar la regla de la pantalla es la zona.
        return (await schedules.PreviewAsync(job.Id, schedule, ct)).IsFailure ? Invalid(Zone) : new Change(mode, schedule);
    }

    private static ValidationError Invalid(string field) => AssistantActionInputs.Invalid(field, ValidationError.ErrorCode);

    private static bool TryMode(string? text, out ScheduledJobMode mode) =>
        Enum.TryParse(text, ignoreCase: true, out mode) && Enum.IsDefined(mode) && !int.TryParse(text, CultureInfo.InvariantCulture, out _);

    private static bool TryDays(string text, out IReadOnlyList<int> days)
    {
        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        var parsed = parts.Select(part => part is [>= '1' and <= '7'] ? part[0] - '0' : 0).ToArray();
        days = parsed.Length == WeekDays ? [] : [.. parsed.Order()];
        return !parsed.Contains(0) && parsed.Distinct().Count() == parsed.Length;
    }

    private static string? Before(string field, ScheduledJobPolicyResponse policy) => field switch
    {
        Mode => ModeText(policy.Mode),
        Days => DaysText(policy.Schedule.Days),
        Time => policy.Schedule.TimeOfDay is { } time ? DisplayFormatter.FormatResource("{0:HH:mm}", CultureInfo.InvariantCulture, time) : null,
        Zone => policy.Schedule.TimeZoneId,
        _ => null,
    };

    private static string Shown(string field, JsonElement written) => field switch
    {
        Mode when TryMode(written.GetString(), out var mode) => ModeText(mode),
        Days when TryDays(written.GetString()!, out var days) => DaysText(days),
        Pause => DisplayFormatter.FormatResource("{0}", CultureInfo.CurrentCulture, written.GetInt32()),
        _ => written.GetString()!,
    };

    private static string ModeText(ScheduledJobMode mode) =>
        ActionTexts.ResourceManager.GetString($"Action.{ActionKey}.Mode.{mode}", CultureInfo.CurrentUICulture)!;

    private static string DaysText(IReadOnlyList<int> days) => days.Count == 0
        ? ActionTexts.ResourceManager.GetString($"Action.{ActionKey}.EveryDay", CultureInfo.CurrentUICulture)!
        : string.Join(", ", days.Select(day => CultureInfo.CurrentUICulture.DateTimeFormat.DayNames[day % WeekDays]));
}
