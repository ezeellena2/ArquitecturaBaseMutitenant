using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Resources;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Platform;

/// <summary>Una hora con precisión de minuto en una zona habilitada, y días ISO sin repetir solo para la frecuencia semanal.</summary>
internal sealed class JobScheduleInputValidator : AbstractValidator<JobScheduleInput>
{
    public JobScheduleInputValidator(ITimeZoneCatalog timeZones)
    {
        RuleFor(schedule => schedule.Kind).Cascade(CascadeMode.Stop).Required()
            .Must(kind => kind is JobScheduleKind.Daily or JobScheduleKind.Weekly).WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(schedule => schedule.Days)
            .Must(days => days is { Count: >= 1 and <= 7 } && days.Distinct().Count() == days.Count && days.All(day => day is >= 1 and <= 7))
            .When(schedule => schedule.Kind == JobScheduleKind.Weekly).WithMessage(_ => ValidationTexts.JobDaysInvalid);
        RuleFor(schedule => schedule.Days).Must(days => days is null or { Count: 0 })
            .When(schedule => schedule.Kind != JobScheduleKind.Weekly).WithMessage(_ => ValidationTexts.JobDaysInvalid);
        RuleFor(schedule => schedule.TimeOfDay).Cascade(CascadeMode.Stop).Required()
            .Must(time => time!.Value.Ticks % TimeSpan.TicksPerMinute == 0).WithMessage(_ => ValidationTexts.JobTimeInvalid);
        RuleFor(schedule => schedule.TimeZoneId).Cascade(CascadeMode.Stop).Required().ValidTimeZone(timeZones);
    }
}

/// <summary>Cambiar un horario exige el motivo y la versión que se leyó. El modo permitido depende del trabajo y lo mira el servicio.</summary>
internal sealed class UpdateScheduledJobRequestValidator : AbstractValidator<UpdateScheduledJobRequest>
{
    public UpdateScheduledJobRequestValidator(ITimeZoneCatalog timeZones)
    {
        RuleFor(request => request.Mode).Cascade(CascadeMode.Stop).Required().IsInEnum().WithMessage(_ => ValidationTexts.FilterInvalid);
        RuleFor(request => request.Schedule!).Required().SetValidator(new JobScheduleInputValidator(timeZones));
        RuleFor(request => request.PausedUntilUtc).Must(until => until is null or { Kind: DateTimeKind.Utc })
            .WithMessage(_ => ValidationTexts.JobPauseInvalid);
        RuleFor(request => request.Version).Required();
        RuleFor(request => request.Reason).Required().Description();
    }
}

/// <summary>Correr borra datos que no vuelven: sin la confirmación explícita no se acepta el pedido.</summary>
internal sealed class RunScheduledJobRequestValidator : AbstractValidator<RunScheduledJobRequest>
{
    public RunScheduledJobRequestValidator()
    {
        RuleFor(request => request.Version).Required();
        RuleFor(request => request.Reason).Required().Description();
        RuleFor(request => request.Confirmed).Equal(true).WithMessage(_ => ValidationTexts.Required);
    }
}
