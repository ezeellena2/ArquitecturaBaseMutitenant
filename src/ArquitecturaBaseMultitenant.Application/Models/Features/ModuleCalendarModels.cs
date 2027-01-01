namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>Condiciones de la prueba que la organización revisa antes de confirmar.</summary>
internal sealed record ModuleTrialOffer(int Days, string TimeZoneId, DateOnly EndsOn);

/// <summary>La vista informa el día de consulta, sin pedirlo de vuelta para confirmar.</summary>
internal sealed record ModuleTrialPreview(DateOnly Today, ModuleTrialOffer Offer);

/// <summary>La prueba empieza al confirmar y conserva el último día ofrecido y su límite exclusivo.</summary>
internal sealed record ModuleTrialPeriod(DateTime StartedAtUtc, int Days, string TimeZoneId, DateOnly EndsOn, DateTime EndsAtUtc);

/// <summary>Fecha mínima de publicación calculada para el catálogo global con el plazo vigente.</summary>
internal sealed record ModulePriceWindow(string TimeZoneId, int NoticeDays, DateOnly EarliestStartsOn);

/// <summary>Fechas selladas al publicar la versión sin modificar los períodos ya cubiertos.</summary>
internal sealed record ModulePriceSchedule(DateOnly StartsOn, DateTime StartsAtUtc, string TimeZoneId,
    int NoticeDays, DateTime NoticeDueAtUtc);
