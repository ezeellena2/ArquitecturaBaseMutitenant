using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using FluentValidation;
using Limits = ArquitecturaBaseMultitenant.Domain.Helpdesk.HelpdeskSettingsLimits;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>
/// El cambio de un tope de Soporte que el Asistente le prepara a un operador (B8c, ADR 0068). Trae solo los topes que pidió, en las
/// unidades de la pantalla, contra la versión que leyó. El motivo lo escribe el operador. Los presupuestos de la clasificación no se
/// proponen: se cambian en la pantalla, con la cuenta del proveedor a la vista.
/// </summary>
internal sealed class PlatformHelpdeskSettingsActionSource(IHelpdeskSettingsReader settings,
    IEnumerable<IValidator<UpdateHelpdeskSettingsRequest>> validators) : IPlatformAssistantActionSource
{
    internal const string ActionKey = "helpdesk.settings.edit@1";
    private const string TargetPath = "target";
    private const string TargetResource = "Action." + ActionKey + ".Target";

    // Cada tope con su propiedad del pedido, cuántas unidades del contrato vale una de la pantalla y cómo se lee.
    private sealed record Limit(string Field, string Property, int Unit, int Minimum, int Maximum, Func<HelpdeskSettingsResponse, int> Read);

    private static readonly Limit[] All =
    [
        new("requestsPerHour", nameof(UpdateHelpdeskSettingsRequest.RequestsPerHour), 1, Limits.MinRequestsPerHour, Limits.MaxRequestsPerHour, row => row.RequestsPerHour),
        new("dailyIncidentLimit", nameof(UpdateHelpdeskSettingsRequest.DailyIncidentLimit), 1, Limits.MinDailyIncidentLimit, int.MaxValue, row => row.DailyIncidentLimit),
        new("maxCaptures", nameof(UpdateHelpdeskSettingsRequest.MaxCaptures), 1, Limits.MinCaptures, Limits.MaxCaptures, row => row.MaxCaptures),
        new("maxCaptureMegabytes", nameof(UpdateHelpdeskSettingsRequest.MaxCaptureMegabytes), 1, Limits.MinCaptureMegabytes, Limits.MaxCaptureMegabytes, row => row.MaxCaptureMegabytes),
        new("videoMaxMegabytes", nameof(UpdateHelpdeskSettingsRequest.VideoMaxBytes), Limits.VideoMegabyte, 1, Limits.MaxVideoBytes / Limits.VideoMegabyte, row => row.VideoMaxBytes),
        new("videoMaxMinutes", nameof(UpdateHelpdeskSettingsRequest.VideoMaxDurationSeconds), Limits.VideoMinute, 1, Limits.MaxVideoSeconds / Limits.VideoMinute, row => row.VideoMaxDurationSeconds),
        new("videoGrantsPerHour", nameof(UpdateHelpdeskSettingsRequest.VideoGrantsPerHour), 1, Limits.MinRequestsPerHour, Limits.MaxRequestsPerHour, row => row.VideoGrantsPerHour),
        new("confirmationDays", nameof(UpdateHelpdeskSettingsRequest.ConfirmationDays), 1, Limits.MinConfirmationDays, Limits.MaxConfirmationDays, row => row.ConfirmationDays),
        new("closedRetentionDays", nameof(UpdateHelpdeskSettingsRequest.ClosedRetentionDays), 1, Limits.MinClosedRetentionDays, Limits.MaxClosedRetentionDays, row => row.ClosedRetentionDays),
        new("inactiveRetentionDays", nameof(UpdateHelpdeskSettingsRequest.InactiveRetentionDays), 1, Limits.MinInactiveRetentionDays, Limits.MaxInactiveRetentionDays, row => row.InactiveRetentionDays),
    ];

    private static readonly AssistantActionDefinition Edit = new()
    {
        Id = "helpdesk.settings.edit",
        Version = 1,
        Kind = AssistantActionKind.Edit,
        Requirement = AssistantActionRequirement.Platform(PlatformPermissions.Settings.Manage),
        SaveRoute = "PUT api/platform/helpdesk/settings",
        Confirmation = AssistantActionConfirmation.Page,
        ConfirmIn = AssistantActionConfirmIn.Screen,
        Exposure = IPlatformAssistantActionSource.WebOnly,
        Screen = "platform.helpdesk.settings",
        Target = new("GET api/platform/helpdesk/settings"),
        Fields = [.. All.Select(limit => new AssistantActionField
        {
            Name = limit.Field,
            Type = AssistantActionFieldType.WholeNumber,
            Minimum = limit.Minimum,
            Maximum = limit.Maximum,
        })],
    };

    private static readonly IReadOnlyList<AssistantActionDefinition> Actions = [Edit];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    public ResourceManager Texts => HelpdeskTexts.ResourceManager;

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.TargetId is not null || draft.CompanyId is not null || !NamesTheSettings(draft.Target))
            return AssistantActionInputs.Invalid(TargetPath, RequestErrors.InvalidRequest.Code);
        if (Check(draft.Values) is { } invalid) return invalid;
        var current = await ReadAsync(cancellationToken);
        return new AssistantActionResolution(Edit, HelpdeskSettings.SingletonId, current.Version,
            [.. draft.Values.Select(value => new AssistantActionResolvedValue(value.Field, value.Value, null, null))])
        {
            NeedsScreen = true,
            PreviousNumbers = draft.Values.ToDictionary(value => value.Field, value => Shown(LimitOf(value.Field)!, current), StringComparer.Ordinal),
        };
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (resolution.TargetId != HelpdeskSettings.SingletonId) return RequestErrors.InvalidRequest;
        var inputs = Inputs(resolution);
        if (Check(inputs) is { } invalid) return invalid;
        var current = await ReadAsync(cancellationToken);
        return new AssistantActionReview(new(HelpdeskSettings.SingletonId, HelpdeskTexts.Get(TargetResource, CultureInfo.CurrentUICulture), current.Version),
            [.. inputs.Select(input => new AssistantActionValueView(input.Field, input.Value, Number(input.Value.GetInt32()), null)
            {
                Before = Number(Shown(LimitOf(input.Field)!, current)),
            })])
        { NeedsScreen = true };
    }

    public async Task<Result> ValidateAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var inputs = Inputs(resolution);
        if (Check(inputs) is { } invalid) return invalid;
        var current = await ReadAsync(cancellationToken);
        if (current.Version != resolution.BaseVersion) return RequestErrors.ConcurrencyConflict;
        var proposed = inputs.ToDictionary(input => input.Field, input => input.Value.GetInt32(), StringComparer.Ordinal);
        int Value(string property)
        {
            var limit = All.Single(item => item.Property == property);
            return proposed.TryGetValue(limit.Field, out var value) ? value * limit.Unit : limit.Read(current);
        }

        var request = new UpdateHelpdeskSettingsRequest(Value(nameof(UpdateHelpdeskSettingsRequest.RequestsPerHour)),
            Value(nameof(UpdateHelpdeskSettingsRequest.MaxCaptures)), Value(nameof(UpdateHelpdeskSettingsRequest.MaxCaptureMegabytes)),
            Value(nameof(UpdateHelpdeskSettingsRequest.ClosedRetentionDays)), Value(nameof(UpdateHelpdeskSettingsRequest.InactiveRetentionDays)),
            current.Version, null, Value(nameof(UpdateHelpdeskSettingsRequest.ConfirmationDays)),
            Value(nameof(UpdateHelpdeskSettingsRequest.DailyIncidentLimit)), Value(nameof(UpdateHelpdeskSettingsRequest.VideoMaxBytes)),
            Value(nameof(UpdateHelpdeskSettingsRequest.VideoMaxDurationSeconds)), Value(nameof(UpdateHelpdeskSettingsRequest.VideoGrantsPerHour)));
        var failure = await RequestValidator.ValidateAsync(request, validators, cancellationToken);
        if (failure is null) return Result.Success();
        // El motivo falta siempre y a propósito: lo escribe el operador en la pantalla.
        var others = failure.Errors.Where(error => !string.Equals(error.Key, nameof(UpdateHelpdeskSettingsRequest.Reason), StringComparison.OrdinalIgnoreCase))
            .ToDictionary(error => error.Key, error => error.Value, StringComparer.Ordinal);
        return others.Count == 0 ? Result.Success()
            : AssistantActionInputs.OnActionFields(new ValidationError(others), property =>
                All.SingleOrDefault(limit => limit.Property == property)?.Field ?? TargetPath);
    }

    private async Task<HelpdeskSettingsResponse> ReadAsync(CancellationToken ct) => await settings.FindAsync(ct) ?? HelpdeskSettingsResponse.Defaults;

    // Hay una sola configuración, y tiene que nombrarla: así no se arma por un texto que hablaba de otra cosa.
    private static bool NamesTheSettings(string? target) => AssistantActionInputs.IsWritten(target)
        && new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("en") }
            .Any(culture => AssistantActionInputs.Same(HelpdeskTexts.ResourceManager.GetString(TargetResource, culture)!, target));

    private static AssistantActionInput[] Inputs(AssistantActionResolution resolution) =>
        [.. resolution.Values.Select(value => new AssistantActionInput(value.Field, value.Written))];

    private static ValidationError? Check(IReadOnlyList<AssistantActionInput> inputs)
    {
        if (inputs.Count == 0) return AssistantActionInputs.Invalid(Edit.Fields[0].Name, ValidationError.ErrorCode);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in inputs)
            if (Edit.Fields.SingleOrDefault(field => field.Name == input.Field) is not { } known || !seen.Add(known.Name) || !known.Accepts(input.Value))
                return AssistantActionInputs.Invalid(input.Field, ValidationError.ErrorCode);
        return null;
    }

    private static Limit? LimitOf(string field) => All.SingleOrDefault(limit => limit.Field == field);

    private static int Shown(Limit limit, HelpdeskSettingsResponse row) => limit.Read(row) / limit.Unit;

    private static string Number(int value) => DisplayFormatter.FormatResource("{0}", CultureInfo.CurrentCulture, value);
}
