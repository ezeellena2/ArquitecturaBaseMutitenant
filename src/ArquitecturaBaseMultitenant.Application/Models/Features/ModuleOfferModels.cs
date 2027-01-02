using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>Un tope con el nombre y la unidad que declara su módulo, en el idioma de quien mira.</summary>
public sealed record ModuleLimitResponse(string Key, string Name, string Unit, ModuleLimitValue Value);

/// <summary>Un precio publicado con su día de vigencia, igual para todas las organizaciones, y los topes que incluye.</summary>
public sealed record ModulePriceResponse(Guid Id, Money Amount, DateOnly StartsOn, DateTime StartsAtUtc, string TimeZoneId,
    int NoticeDays, DateTime NoticeDueAtUtc, IReadOnlyList<ModuleLimitResponse> Limits);

/// <summary>Lo que se promete antes de confirmar la prueba. <c>Today</c> solo se muestra: la hora la pone el servidor al confirmar.</summary>
public sealed record ModuleTrialOfferResponse(DateOnly Today, int Days, string TimeZoneId, DateOnly EndsOn);

/// <summary>La prueba usada, con el día y la zona que se prometieron.</summary>
public sealed record ModuleTrialResponse(Guid Id, DateTime StartedAtUtc, int Days, string TimeZoneId, DateOnly EndsOn, DateTime EndsAtUtc)
{
    internal static ModuleTrialResponse From(ModuleTrial trial) =>
        new(trial.Id, trial.StartedAtUtc, trial.Days, trial.TimeZoneId, trial.EndsOn, trial.EndsAtUtc);
}

/// <summary>La promesa que la persona revisó. Si ya no es la misma, la prueba no empieza.</summary>
public sealed record StartModuleTrialRequest(int? Days, string? TimeZoneId, DateOnly? EndsOn);
