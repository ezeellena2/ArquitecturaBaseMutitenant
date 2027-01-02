using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Models.Platform;

/// <summary>De dónde sale el tope que rige para la organización.</summary>
public enum ModuleLimitSource { Platform, Plan, Override }

/// <summary>
/// Un tope de una organización como lo ve Plataforma: el máximo general, lo que incluye su plan, su excepción y lo que rige. Sin
/// excepción, la versión es cero.
/// </summary>
public sealed record PlatformLimitResponse(string Key, string Module, string ModuleName, string Name, string Unit, int? Minimum,
    ModuleLimitValue PlatformMax, ModuleLimitValue? PlanValue, ModuleLimitValue? Override, DateOnly? ExpiresOn, string? Reason,
    ModuleLimitValue Effective, ModuleLimitSource Source, uint Version);

/// <summary>La excepción guardada, con lo que solo lee Plataforma.</summary>
public sealed record ModuleOverrideDetailRow(string Key, DateOnly? ExpiresOn, string Reason, uint Version);

public sealed record SetModuleLimitRequest(ModuleLimitValue? Value, DateOnly? ExpiresOn, uint? Version, string? Reason);
public sealed record RemoveModuleLimitRequest(uint? Version, string? Reason);
