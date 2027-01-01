using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using Limits = ArquitecturaBaseMultitenant.Domain.Helpdesk.HelpdeskSettingsLimits;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;

/// <summary>El cambio siempre identifica la versión que vio el operador y el motivo.</summary>
internal sealed class UpdateHelpdeskSettingsRequestValidator : AbstractValidator<UpdateHelpdeskSettingsRequest>
{
    public UpdateHelpdeskSettingsRequestValidator()
    {
        RuleFor(request => request.RequestsPerHour).NotNull().WithMessage(_ => ValidationTexts.Required)
            .InclusiveBetween(Limits.MinRequestsPerHour, Limits.MaxRequestsPerHour).WithMessage(_ => ValidationTexts.NumberRange);
        RuleFor(request => request.MaxCaptures).NotNull().WithMessage(_ => ValidationTexts.Required)
            .InclusiveBetween(Limits.MinCaptures, Limits.MaxCaptures).WithMessage(_ => ValidationTexts.NumberRange);
        RuleFor(request => request.MaxCaptureMegabytes).NotNull().WithMessage(_ => ValidationTexts.Required)
            .InclusiveBetween(Limits.MinCaptureMegabytes, Limits.MaxCaptureMegabytes).WithMessage(_ => ValidationTexts.NumberRange);
        RuleFor(request => request.ClosedRetentionDays).NotNull().WithMessage(_ => ValidationTexts.Required)
            .InclusiveBetween(Limits.MinClosedRetentionDays, Limits.MaxClosedRetentionDays).WithMessage(_ => ValidationTexts.NumberRange);
        RuleFor(request => request.InactiveRetentionDays).NotNull().WithMessage(_ => ValidationTexts.Required)
            .InclusiveBetween(Limits.MinInactiveRetentionDays, Limits.MaxInactiveRetentionDays).WithMessage(_ => ValidationTexts.NumberRange)
            .Must((request, days) => days is null || request.ClosedRetentionDays is null || days >= request.ClosedRetentionDays)
            .WithMessage(_ => HelpdeskTexts.Get("Helpdesk.Validation.RetentionOrder", CultureInfo.CurrentUICulture));
        RuleFor(request => request.ConfirmationDays)
            .InclusiveBetween(Limits.MinConfirmationDays, Limits.MaxConfirmationDays).WithMessage(_ => ValidationTexts.NumberRange);
        RuleFor(request => request.DailyIncidentLimit)
            .InclusiveBetween(Limits.MinDailyIncidentLimit, int.MaxValue).WithMessage(_ => ValidationTexts.NumberRange);
        RuleFor(request => request.VideoMaxBytes)
            .InclusiveBetween(Limits.VideoMegabyte, Limits.MaxVideoBytes).WithMessage(_ => ValidationTexts.NumberRange)
            .Must(value => value.GetValueOrDefault() % Limits.VideoMegabyte == 0).WithMessage(_ => ValidationTexts.NumberRange);
        RuleFor(request => request.VideoMaxDurationSeconds)
            .InclusiveBetween(Limits.VideoMinute, Limits.MaxVideoSeconds).WithMessage(_ => ValidationTexts.NumberRange)
            .Must(value => value.GetValueOrDefault() % Limits.VideoMinute == 0).WithMessage(_ => ValidationTexts.NumberRange);
        RuleFor(request => request.VideoGrantsPerHour)
            .InclusiveBetween(Limits.MinRequestsPerHour, Limits.MaxRequestsPerHour).WithMessage(_ => ValidationTexts.NumberRange);
        RuleFor(request => request.DailyClassificationBudget)
            .Must(value => value is null || value.Amount >= 0).WithMessage(_ => ValidationTexts.NumberRange);
        RuleFor(request => request.MonthlyClassificationBudget)
            .Must(value => value is null || value.Amount >= 0).WithMessage(_ => ValidationTexts.NumberRange);
        RuleFor(request => request.Version).NotNull().WithMessage(_ => ValidationTexts.Required);
        RuleFor(request => request.Reason).Required().Description();
    }
}
