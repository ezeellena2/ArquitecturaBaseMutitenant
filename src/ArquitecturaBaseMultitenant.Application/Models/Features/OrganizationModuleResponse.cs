using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>Estado visible para la organización. La respuesta del pedido nunca incluye el motivo interno del operador.</summary>
public sealed record OrganizationModuleResponse(string Key, string Name, string Description, string WhenOff,
    bool Offered, OrganizationModuleState State, bool Available, DateOnly? EndsOn, DateOnly? EndedOn,
    ModuleEndReason? EndedBy, IReadOnlyList<ModuleSourceResponse> Sources, OrganizationModuleRequestResponse? Request,
    IReadOnlyList<string> Can);

public enum OrganizationModuleState { Off, Requested, Rejected, On }
public enum ModuleEndReason { Date, Platform }
public enum ModuleSource { Platform, Courtesy, Request }

public sealed record ModuleSourceResponse(ModuleSource Source, DateOnly? EndsOn);
public sealed record ModuleRequestedResponse(Guid Id);
public sealed record OrganizationModuleRequestResponse(Guid Id, ModuleRequestState State, DateTime RequestedAtUtc,
    DateTime? DecidedAtUtc, string? PublicReason, uint Version);
