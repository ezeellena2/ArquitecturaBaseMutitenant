using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Validation;

/// <summary>Reglas de forma compartidas por los pedidos del módulo; las de negocio viven en los servicios.</summary>
internal static class WhatsAppRequestRules
{
    /// <summary>
    /// El alta de un número, igual en la organización y en Plataforma: el código de Meta, el número y la cuenta. En coexistencia
    /// el alta trae solo la cuenta: el número se resuelve desde ella. Recibe <c>Expression</c>, por eso es <c>internal</c>
    /// (<c>ApplicationPublicApiTests</c>), como <c>PlatformFactorCodeRules</c>.
    /// </summary>
    internal static void NumberToConnect<T>(this AbstractValidator<T> validator, Expression<Func<T, string?>> code,
        Expression<Func<T, string?>> phoneNumberId, Expression<Func<T, string?>> wabaId, Func<T, bool?> coexistence,
        Expression<Func<T, Guid?>> expectedChannelId, Expression<Func<T, string?>> selectionToken,
        Expression<Func<T, string?>> selectedPhoneNumberId)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(phoneNumberId);
        ArgumentNullException.ThrowIfNull(wabaId);
        ArgumentNullException.ThrowIfNull(coexistence);
        ArgumentNullException.ThrowIfNull(expectedChannelId);
        ArgumentNullException.ThrowIfNull(selectionToken);
        ArgumentNullException.ThrowIfNull(selectedPhoneNumberId);

        var hasSelection = selectionToken.Compile();
        validator.RuleFor(expectedChannelId).Must(id => id is null || id != Guid.Empty)
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.SelectionInvalid"));
        validator.RuleFor(code).NotEmpty().When(request => string.IsNullOrWhiteSpace(hasSelection(request)))
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));
        validator.RuleFor(code).MaximumLength(WhatsAppTextLimits.SignupCode).WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.TooLong"));
        validator.RuleFor(phoneNumberId).NotEmpty()
            .When(request => string.IsNullOrWhiteSpace(hasSelection(request)) && coexistence(request) != true)
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));
        validator.RuleFor(phoneNumberId).MaximumLength(WhatsAppTextLimits.MetaIdentifier).WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.TooLong"));
        validator.RuleFor(wabaId).NotEmpty().When(request => string.IsNullOrWhiteSpace(hasSelection(request)))
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));
        validator.RuleFor(wabaId).MaximumLength(WhatsAppTextLimits.MetaIdentifier).WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.TooLong"));
        validator.RuleFor(selectionToken).MaximumLength(WhatsAppTextLimits.SelectionToken)
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.TooLong"));
        validator.RuleFor(selectedPhoneNumberId).NotEmpty().When(request => !string.IsNullOrWhiteSpace(hasSelection(request)))
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));
        validator.RuleFor(selectedPhoneNumberId).MaximumLength(WhatsAppTextLimits.MetaIdentifier)
            .WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.TooLong"));
    }

    /// <summary>
    /// El bot, igual en la organización y en Plataforma: la bienvenida, el texto fuera de horario, el horario con la zona del
    /// catálogo de referencia (como la de la organización), el menú y la versión. La zona se juzga solo si llega el horario, en
    /// el campo <c>Schedule.TimeZoneId</c>. Recibe <c>Expression</c>, por eso es <c>internal</c>.
    /// </summary>
    internal static void BotSetup<T>(this AbstractValidator<T> validator, Expression<Func<T, string?>> welcome,
        Expression<Func<T, string?>> outOfHours, Expression<Func<T, WhatsAppBotScheduleInput?>> schedule,
        Expression<Func<T, IReadOnlyList<WhatsAppBotMenuOptionInput>?>> menu, Expression<Func<T, uint?>> version, ITimeZoneCatalog timeZones)
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(welcome);
        ArgumentNullException.ThrowIfNull(outOfHours);
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(timeZones);

        validator.RuleFor(welcome).NotEmpty().WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));
        validator.RuleFor(welcome).MaximumLength(WhatsAppTextLimits.BotText).WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.TooLong"));
        validator.RuleFor(outOfHours).NotEmpty().WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.Required"));
        validator.RuleFor(outOfHours).MaximumLength(WhatsAppTextLimits.BotText).WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.TooLong"));
        validator.RuleFor(schedule).Must(IsValidSchedule).WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.ScheduleInvalid"));
        validator.RuleFor(schedule).ChildRules(input => input.RuleFor(value => value!.TimeZoneId).ValidTimeZone(timeZones));
        validator.RuleFor(menu).Must(IsValidMenu).WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.MenuInvalid"));
        validator.RuleFor(version).NotNull().WithMessage(_ => WhatsAppTexts.Get("WhatsApp.Validation.VersionRequired"));
    }

    internal static bool IsValidSchedule(WhatsAppBotScheduleInput? schedule) =>
        schedule is { TimeZoneId: { Length: > 0 }, Days: { } days } && days.Count <= 7
        && days.All(day => day is { Day: { } weekday, From: { } from, To: { } to } && Enum.IsDefined(weekday) && from < to)
        && days.Select(day => day.Day).Distinct().Count() == days.Count;

    /// <summary>
    /// La forma de cada opción. El tope de 10 es una regla del bot (WhatsApp.Bot.TooManyOptions): en Plataforma también
    /// cuenta la opción del sistema. Acá solo se cortan los pedidos desmedidos.
    /// </summary>
    internal static bool IsValidMenu(IReadOnlyList<WhatsAppBotMenuOptionInput>? menu) =>
        menu is not null && menu.Count <= WhatsAppFeature.MaxMenuOptions * 2 && menu.All(option =>
            option is { Label: { Length: > 0 and <= WhatsAppTextLimits.MenuLabel }, Action: { } action } && Enum.IsDefined(action)
            && (action == WhatsAppBotAction.Team
                ? option.TeamId is { } team && team != Guid.Empty && option.Reply is null
                : option.TeamId is null && option.Reply is { Length: > 0 and <= WhatsAppTextLimits.BotText }));

    internal static bool AreValidIds(IReadOnlyList<Guid>? ids) =>
        ids is not null && ids.All(id => id != Guid.Empty) && ids.Distinct().Count() == ids.Count;

    /// <summary>Los integrantes de un equipo: el PUT reemplaza la lista entera, con un tope.</summary>
    internal static bool AreValidMembers(IReadOnlyList<Guid>? ids) => AreValidIds(ids) && ids!.Count <= WhatsAppFeature.MaxTeamMembers;

    internal static bool IsValidNotice(int? minutes) => minutes is null || WhatsAppFeature.NotifyAfterMinutesOptions.Contains(minutes.Value);

    internal static bool AreValidVariables(IReadOnlyList<string>? values) =>
        values is null || values.Count <= WhatsAppFeature.MaxTemplateVariables
        && values.All(value => value is { Length: > 0 and <= WhatsAppTextLimits.TemplateVariable });

    internal static bool AreValidTemplateVariables(IReadOnlyList<WhatsAppTemplateVariableInput>? values) =>
        values is null || values.Count <= WhatsAppFeature.MaxTemplateVariables && values.All(value =>
            value is { Label: { Length: > 0 and <= TextLimits.ShortName }, Example: { Length: > 0 and <= WhatsAppTextLimits.TemplateVariable } });

    internal static bool AreValidTags(IReadOnlyList<string>? tags) =>
        tags is null || tags.Count <= WhatsAppFeature.MaxContactTags && tags.All(tag => tag is { Length: > 0 and <= WhatsAppTextLimits.Tag })
        && tags.Distinct(StringComparer.OrdinalIgnoreCase).Count() == tags.Count;

    internal static bool IsValidAudience(WhatsAppAudienceKind? kind, string? tag) => kind switch
    {
        WhatsAppAudienceKind.AllAccepting => tag is null,
        WhatsAppAudienceKind.Tag => tag is { Length: > 0 and <= WhatsAppTextLimits.Tag },
        _ => false,
    };
}
