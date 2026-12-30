using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppMembershipEndTests
{
    [Fact]
    public async Task Only_the_departing_members_period_is_revoked_in_the_current_organization()
    {
        var ct = TestContext.Current.CancellationToken;
        var tenant = new FakeTenantContext { TenantId = Guid.NewGuid() };
        var repository = new RecordedRevocations();
        var participant = new WhatsAppMembershipEndParticipant(tenant, repository);
        var user = Guid.NewGuid();
        var period = Guid.NewGuid();
        var context = new MembershipEndContext(tenant.RequiredTenantId, Guid.NewGuid(), period, user, null);
        await participant.OnEndedAsync(context with { PeriodId = null }, ct);
        await participant.OnEndedAsync(context with { UserId = null }, ct);
        await Assert.ThrowsAsync<InvalidOperationException>(() => participant.OnEndedAsync(context with { TenantId = Guid.NewGuid() }, ct));
        Assert.Empty(repository.Calls);
        await participant.OnEndedAsync(context, ct);
        Assert.Equal((user, period), Assert.Single(repository.Calls));
    }

    private sealed class RecordedRevocations : IWhatsAppAssistantAccessRepository
    {
        internal List<(Guid UserId, Guid PeriodId)> Calls { get; } = [];
        public Task RevokeAsync(Guid userId, Guid periodId, CancellationToken ct)
        {
            Calls.Add((userId, periodId));
            return Task.CompletedTask;
        }
    }
}
