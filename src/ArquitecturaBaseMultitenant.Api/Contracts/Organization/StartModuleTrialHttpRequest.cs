using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Organization;

/// <summary>La promesa que revisó la persona antes de confirmar: cuántos días, en qué zona y el último día incluido.</summary>
public sealed record StartModuleTrialHttpRequest(int? Days, string? TimeZoneId, DateOnly? EndsOn)
{
    public StartModuleTrialRequest ToModel() => new(Days, TimeZoneId, EndsOn);
}
