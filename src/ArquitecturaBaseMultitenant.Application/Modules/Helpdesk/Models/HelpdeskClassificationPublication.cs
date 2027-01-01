using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Disponibilidad publicada por Plataforma para informar antes del alta. No autoriza un intento.</summary>
internal sealed record HelpdeskClassificationPublication(OpenRouterClassificationRoute Route, uint ConnectionVersion,
    uint SettingsVersion, DateTime FromUtc, DateTime UntilUtc);
