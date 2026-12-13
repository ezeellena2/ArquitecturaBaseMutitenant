using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Assistant;

public sealed class AssistantHomeAuthoringHandoffTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 17, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_single_operation_keeps_the_ordinary_title_and_qualified_prices_at_their_original_sequence()
    {
        var original = Price("ordinary", 1m);
        var title = Price("title", 2m);
        var qualified = Price("qualified", 7m);
        var operation = Operation(original, title, Access.Business);
        operation.MarkInvoked();

        Assert.True(operation.TrySealAuthoringPrice(2, qualified, Amount(12m)));
        Assert.Same(original, operation.PriceForCall(1, title: false));
        Assert.Same(original, operation.PriceForCall(2, title: false));
        Assert.Same(qualified, operation.PriceForCall(3, title: false));
        Assert.Same(title, operation.PriceForCall(4, title: true));
        Assert.False(operation.UsesAuthoringPriceFor(2));
        Assert.True(operation.UsesAuthoringPriceFor(3));
        Assert.Equal(12m, operation.ReservedCost.Amount);
        Assert.Equal(AssistantFinancialState.Invoked, operation.State);
        Assert.Equal(17, operation.DailyLimit);
        Assert.False(operation.TrySealAuthoringPrice(3, Price("other", 10m), Amount(20m)));
        Assert.Same(qualified, operation.PriceForCall(4, title: false));
    }

    [Fact]
    public void Only_an_invoked_business_operation_can_seal_the_second_price()
    {
        var original = Price("ordinary", 1m);
        var qualified = Price("qualified", 7m);
        var personal = Operation(original, null, Access.Consumer);
        personal.MarkInvoked();
        Assert.False(personal.TrySealAuthoringPrice(1, qualified, Amount(12m)));

        var business = Operation(original, null, Access.Business);
        Assert.False(business.TrySealAuthoringPrice(1, qualified, Amount(12m)));
        business.MarkInvoked();
        Assert.Throws<ArgumentException>(() => business.TrySealAuthoringPrice(1, qualified, Amount(1m)));
        business.Complete(Now);
        Assert.False(business.TrySealAuthoringPrice(1, qualified, Amount(12m)));
        Assert.Same(original, business.PriceForCall(2, title: false));
    }

    [Theory]
    [InlineData(false, false, false, false, 1)]
    [InlineData(true, false, false, false, 2)]
    [InlineData(false, true, false, false, 4)]
    [InlineData(false, false, true, false, 4)]
    [InlineData(false, false, false, true, 5)]
    [InlineData(true, true, false, true, 5)]
    public void Only_turns_admitted_to_handoff_use_the_new_home_engine(bool actions, bool audio, bool authoring, bool handoff, int version)
    {
        var work = Work(actions, audio, authoring, handoff);
        Assert.Equal(version, work.EngineVersion);
    }

    [Fact]
    public void A_handoff_requires_a_finished_ordinary_call_the_live_lease_and_the_original_sequence()
    {
        var work = Work(false, false, false, true);
        var lease = Guid.NewGuid();
        var previous = Guid.NewGuid();
        var planned = new AssistantHomeAuthoringHandoff(AssistantHomeAuthoringKind.Continue, previous,
            Guid.NewGuid(), "qualified", "Low");
        Assert.True(work.Claim(lease, Now, TimeSpan.FromSeconds(10)));
        Assert.False(work.TrySealAuthoringHandoff(planned, lease, 1, Now));
        work.BeginCall(1);
        Assert.False(work.TrySealAuthoringHandoff(planned, lease, 1, Now));
        work.EndCall();
        Assert.False(work.TrySealAuthoringHandoff(planned, Guid.NewGuid(), 1, Now));
        Assert.False(work.TrySealAuthoringHandoff(planned, lease, 2, Now));
        Assert.False(work.TrySealAuthoringHandoff(planned, lease, 1, Now.AddSeconds(10)));

        Assert.True(work.TrySealAuthoringHandoff(planned, lease, 1, Now));
        Assert.Equal(AssistantHomeAuthoringKind.Continue, work.AuthoringHandoffKind);
        Assert.Equal(previous, work.AuthoringHandoffProposalId);
        Assert.Equal(planned.ModelId, work.ModelId);
        Assert.Equal("qualified", work.ProviderModelId);
        Assert.Equal(1, work.CallSequence);
        Assert.False(work.TrySealAuthoringHandoff(planned, lease, 1, Now));

        work.BeginCall(2);
        Assert.True(work.CallStarted);
        Assert.Equal(2, work.CallSequence);
    }

    [Fact]
    public void An_old_engine_cannot_switch_after_a_call()
    {
        var work = Work(false, true, false, false);
        var lease = Guid.NewGuid();
        Assert.True(work.Claim(lease, Now, TimeSpan.FromSeconds(10)));
        work.BeginCall(1);
        work.EndCall();
        var planned = new AssistantHomeAuthoringHandoff(AssistantHomeAuthoringKind.Form, null, Guid.NewGuid(), "qualified", "Low");

        Assert.False(work.TrySealAuthoringHandoff(planned, lease, 1, Now));
        Assert.Equal("ordinary", work.ProviderModelId);
    }

    private static AssistantTurnWork Work(bool actions, bool audio, bool authoring, bool handoff) =>
        AssistantTurnWork.Create(Guid.NewGuid(), Guid.NewGuid(), Access.Business, Guid.NewGuid(), TenantKind.Business, "es-AR",
            "America/Argentina/Buenos_Aires", null, Guid.NewGuid(), "ordinary", "Low", AssistantKeyFunding.PlatformKey,
            Now, Now.AddMinutes(5), actions, audio, authoring, handoff);

    private static AssistantFinancialOperation Operation(AssistantPriceSnapshot price, AssistantPriceSnapshot? title, Access access) =>
        AssistantFinancialOperation.Create(Guid.NewGuid(), new(Guid.NewGuid(), access, Guid.NewGuid()), AssistantKeyFunding.PlatformKey,
            DateOnly.FromDateTime(Now), 17, Guid.NewGuid(), Amount(30m), Amount(5m), price, title, Now);

    private static AssistantPriceSnapshot Price(string model, decimal rate)
    {
        var price = Amount(rate);
        return AssistantPriceSnapshot.Create(Guid.NewGuid(), model, "test", price, price, price, price, price,
            null, null, null, null, null, null);
    }

    private static Money Amount(decimal value) => new(value, CurrencyCode.Create("USD").Value);
}
