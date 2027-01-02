using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Features;

/// <summary>Decisión global de Plataforma sobre nuevos pedidos. Retirarla conserva todas las habilitaciones.</summary>
public sealed class ModuleOffer : Entity, IGlobalSecurityAudited, IVersioned
{
    private ModuleOffer() { }
    SecurityEventType IGlobalSecurityAudited.SecurityEventType => SecurityEventType.ModuleOfferChanged;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => null;
    public string FeatureKey { get; private set; } = string.Empty;
    public bool IsOffered { get; private set; }
    /// <summary>Se puede pedir a Plataforma. Nace prendido para conservar lo que ya se ofrecía.</summary>
    public bool AllowsRequest { get; private set; } = true;
    /// <summary>La organización puede empezar sola una prueba gratis.</summary>
    public bool AllowsTrial { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }
    public uint Version { get; private set; }

    public static ModuleOffer Create(FeatureDefinition module, bool offered, string reason, bool allowsRequest = true, bool allowsTrial = false)
    {
        ArgumentNullException.ThrowIfNull(module);
        var offer = new ModuleOffer { FeatureKey = module.Key };
        offer.Update(offered, reason, allowsRequest, allowsTrial);
        return offer;
    }

    public void Update(bool offered, string reason, bool allowsRequest = true, bool allowsTrial = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        IsOffered = offered;
        AllowsRequest = allowsRequest;
        AllowsTrial = allowsTrial;
        Reason = reason.Trim();
    }
}
