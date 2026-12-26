using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Common;

/// <summary>Qué error recibe quien llega a una organización en pausa y quien entró antes de que se movieran sus datos (E10-H, K1).</summary>
public sealed class TenantAvailabilityTests
{
    [Fact]
    public void An_organization_that_never_moved_rejects_nobody()
    {
        Assert.Null(TenantAvailability.Always.Rejection);
        Assert.Null(TenantAvailability.Always.RejectionFor(sessionRevision: 0));
    }

    [Theory]
    [InlineData(TenantAvailabilityState.Maintenance, TenantErrors.MaintenanceCode)]
    [InlineData(TenantAvailabilityState.DataUnavailable, TenantErrors.DataUnavailableCode)]
    public void A_paused_organization_says_why_even_to_a_session_from_before(TenantAvailabilityState state, string code)
    {
        var availability = new TenantAvailability(state, Revision: 3);

        Assert.Equal(code, availability.Rejection?.Code);
        Assert.Equal(code, availability.RejectionFor(sessionRevision: 3)?.Code);
        Assert.Equal(code, availability.RejectionFor(sessionRevision: 2)?.Code);
        Assert.Equal(ErrorType.ServiceUnavailable, availability.Rejection?.Type);
    }

    [Fact]
    public void A_session_from_before_the_last_maintenance_has_to_enter_again()
    {
        var reopened = new TenantAvailability(TenantAvailabilityState.Available, Revision: 1);

        Assert.Null(reopened.Rejection);
        Assert.Null(reopened.RejectionFor(sessionRevision: 1));
        var error = reopened.RejectionFor(sessionRevision: 0);
        Assert.Equal(TenantErrors.ReloadRequiredCode, error?.Code);
        Assert.Equal(ErrorType.ServiceUnavailable, error?.Type);
    }
}
