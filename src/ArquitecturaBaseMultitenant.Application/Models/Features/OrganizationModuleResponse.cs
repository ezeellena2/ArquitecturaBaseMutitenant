using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>Estado visible para la organización. La respuesta del pedido nunca incluye el motivo interno del operador.</summary>
public sealed record OrganizationModuleResponse(string Key, string Name, string Description, string WhenOff,
    bool Offered, OrganizationModuleState State, bool Available, DateOnly? EndsOn, DateOnly? EndedOn,
    ModuleEndReason? EndedBy, IReadOnlyList<ModuleSourceResponse> Sources, OrganizationModuleRequestResponse? Request,
    IReadOnlyList<string> Can)
{
    /// <summary>Plataforma acepta pedidos de este módulo. Un módulo puede ofrecerse solo para probarlo.</summary>
    public bool AllowsRequest { get; init; } = true;
    public ModulePriceResponse? CurrentPrice { get; init; }
    public ModulePriceResponse? NextPrice { get; init; }
    public ModuleTrialOfferResponse? TrialOffer { get; init; }
    public ModuleTrialResponse? SelfTrial { get; init; }
    public IReadOnlyList<ModuleLimitResponse> Limits { get; init; } = [];
}

public enum OrganizationModuleState { Off, Requested, Rejected, On }
public enum ModuleEndReason { Date, Platform }
public enum ModuleSource { Platform, Courtesy, Request, Trial }

public sealed record ModuleSourceResponse(ModuleSource Source, DateOnly? EndsOn);
public sealed record ModuleRequestedResponse(Guid Id);
public sealed record OrganizationModuleRequestResponse(Guid Id, ModuleRequestState State, DateTime RequestedAtUtc,
    DateTime? DecidedAtUtc, string? PublicReason, uint Version);
