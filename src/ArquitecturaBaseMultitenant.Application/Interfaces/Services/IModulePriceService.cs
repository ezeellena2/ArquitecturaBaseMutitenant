using System.Collections.Immutable;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Publicación de un precio desde Plataforma. No cambia la cobertura de ningún contrato.</summary>
internal interface IModulePriceService
{
    Task<Result<Guid>> PublishAsync(string key, Money amount, DateOnly startsOn, ImmutableArray<ModuleLimitCeiling> limits,
        string reason, CancellationToken ct);
}
