using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Features;

/// <summary>Disponibilidad comercial de una prueba con las vías releídas y sin consumir el beneficio.</summary>
public sealed class ModuleTrialPolicyTests
{
    private static readonly DateTime EndUtc = new(2027, 2, 1, 3, 0, 0, DateTimeKind.Utc);
    private static readonly TenantFeatureRow Courtesy = new("fixture", true, TenantFeatureSource.Trial, EndUtc, 1);
    private static readonly OrganizationModuleStateRow Offered = new(new("fixture", FeatureScope.Business, false),
        "Fixture", "", "", true, false, [Courtesy], null, "UTC")
    { AllowsTrial = true };

    [Fact]
    public void Courtesy_prevents_overlap_but_does_not_consume_the_commercial_trial()
    {
        Assert.False(ModuleTrialPolicy.IsCommerciallyAvailable(Offered, false, EndUtc.AddTicks(-1)));
        Assert.True(ModuleTrialPolicy.IsCommerciallyAvailable(Offered, false, EndUtc));
        Assert.False(ModuleTrialPolicy.IsCommerciallyAvailable(Offered, true, EndUtc));
    }

    [Fact]
    public void A_used_trial_stays_used_without_active_grants_or_the_original_manager()
    {
        var current = Offered with { Grants = [] };
        Assert.False(ModuleTrialPolicy.IsCommerciallyAvailable(current, true, EndUtc.AddDays(30)));
        Assert.True(ModuleTrialPolicy.IsCommerciallyAvailable(current, false, EndUtc.AddDays(30)));
    }

    [Fact]
    public void Any_other_active_grant_for_the_same_module_prevents_trial()
    {
        var active = Courtesy with { Source = TenantFeatureSource.Approved, ExpiresAtUtc = null };
        var current = Offered with { Grants = [Courtesy, active] };

        Assert.False(ModuleTrialPolicy.IsCommerciallyAvailable(current, false, EndUtc));
        Assert.True(ModuleTrialPolicy.IsCommerciallyAvailable(current with { Grants = [active with { Key = "other" }] }, false, EndUtc));
    }

    [Fact]
    public void An_absent_offer_or_personal_only_module_cannot_start_a_trial()
    {
        var personal = Offered with { Module = Offered.Module with { Scope = FeatureScope.Consumer } };
        Assert.False(ModuleTrialPolicy.IsCommerciallyAvailable(Offered with { Offered = false }, false, EndUtc));
        Assert.False(ModuleTrialPolicy.IsCommerciallyAvailable(personal, false, EndUtc));
        Assert.False(ModuleTrialPolicy.IsCommerciallyAvailable(Offered with { AllowsTrial = false }, false, EndUtc));
        // Durante un corte técnico no se gasta la única prueba.
        Assert.False(ModuleTrialPolicy.IsCommerciallyAvailable(Offered with { Emergency = true }, false, EndUtc));
    }

    [Fact]
    public void An_enabled_by_default_module_does_not_need_an_explicit_grant()
    {
        var current = Offered with { Module = Offered.Module with { DefaultEnabled = true }, Grants = [] };
        Assert.False(ModuleTrialPolicy.IsCommerciallyAvailable(current, false, EndUtc));
    }
}
