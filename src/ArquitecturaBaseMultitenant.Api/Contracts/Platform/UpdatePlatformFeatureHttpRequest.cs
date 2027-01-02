using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Platform;

/// <summary>Recibe el cambio de vigencia y las versiones de las vías que el operador revisó en la ficha.</summary>
public sealed record UpdatePlatformFeatureHttpRequest(bool? Enabled, PlatformFeatureSource? Source,
    DateOnly? ExpiresOn, uint? Version, string? Reason, uint? ApprovedVersion = null, uint? SelfTrialVersion = null)
{
    public override string ToString() => nameof(UpdatePlatformFeatureHttpRequest);
    public UpdatePlatformFeatureRequest ToModel() => new(Enabled, Source, ExpiresOn, Version, Reason, ApprovedVersion, SelfTrialVersion);
}
