using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>
/// Ensayo S5 aislado. Las cantidades y tarifas son hipótesis del 30/12 para el doble.
/// Comprueba el corte local y la atribución con B5. No acredita un precio, un tope externo ni el pagador de producción.
/// </summary>
public sealed class HelpdeskClassificationTrialTests
{
    private static readonly CurrencyCode Usd = CurrencyCode.Create("USD").Value;
    private static readonly OpenRouterUsageAccount Platform = new(null, OpenRouterOwner.Platform);
    private static readonly OpenRouterUsageRequest Request = new("test.helpdesk.classification", "test-sonnet-5.5", Platform.Owner);

    [Fact]
    public void Twelve_synthetic_requests_three_passes_charge_only_platform_and_stop_before_call_37()
    {
        var trial = new Trial();
        for (var pass = 1; pass <= 3; pass++)
            for (var sample = 1; sample <= 12; sample++)
                Assert.True(trial.Run((sample, pass)));

        Assert.Equal(36, trial.Calls);
        Assert.Equal(new Money(0.972m, Usd), trial.Spent);
        Assert.Equal(0m, trial.Pending.Amount);
        Assert.Equal(36, trial.Entries.Count(entry => entry.Kind == Movement.Reservation));
        Assert.Equal(36, trial.Entries.Count(entry => entry.Kind == Movement.Charge));
        Assert.All(trial.Entries, entry =>
        {
            Assert.Equal(Platform, entry.Account);
            Assert.Equal(new Money(0.027m, Usd), entry.Amount);
        });
        // Otra llamada cabría por importe (0,999). Debe cortarse por cantidad.
        Assert.False(trial.Run((13, 1)));
        Assert.Equal(36, trial.Calls);
        Assert.Equal(72, trial.Entries.Count);
    }

    [Theory]
    [InlineData(23000, true)]
    [InlineData(23001, false)]
    public void Projected_total_includes_unsettled_amount_before_reserving_even_one_more_call(
        int pendingMillionths, bool allowed)
    {
        // Saldo previo sintético que aísla el corte monetario del corte por cantidad.
        var trial = new Trial(0.950m, pendingMillionths / 1_000_000m);
        Assert.Equal(allowed, trial.Run((1, 1)));
        Assert.Equal(allowed ? 1 : 0, trial.Calls);
        Assert.Equal(allowed ? 2 : 0, trial.Entries.Count);
        Assert.Equal(allowed ? 1m : 0.973001m, trial.Spent.Add(trial.Pending).Amount);
    }

    [Fact]
    public void Neither_organization_can_join_the_platform_trial_even_if_the_platform_connection_is_allowed()
    {
        foreach (var owner in new[] { OpenRouterOwner.Platform, OpenRouterOwner.Organization })
        {
            var trial = new Trial();
            var organization = Guid.CreateVersion7();
            var scope = trial.Scope;
            trial.Scope = scope with
            {
                Actor = scope.Actor with { Access = Access.Business, OrganizationId = organization, PeriodId = Guid.CreateVersion7() },
                Allowed = Request with { Owner = owner },
                Connection = scope.Connection! with { OrganizationId = owner == OpenRouterOwner.Platform ? null : organization },
                Limits = scope.Limits! with { Account = new(organization, owner) },
            };
            Assert.True(OpenRouterUsagePolicy.Resolve(trial.Scope.Allowed, trial.Scope).IsSuccess);
            Assert.False(trial.Run((1, 1)));
            Assert.Empty(trial.Entries);
            Assert.Equal(0, trial.Calls);
        }
    }

    [Theory]
    [InlineData("input")]
    [InlineData("output")]
    [InlineData("extras")]
    [InlineData("rate")]
    [InlineData("model")]
    [InlineData("quota")]
    public void A_changed_assumption_or_lost_quota_stops_before_any_side_effect(string change)
    {
        var trial = new Trial();
        var quote = new Quote();
        switch (change)
        {
            case "input": quote = quote with { Input = 8501 }; break;
            case "output": quote = quote with { Output = 1001 }; break;
            case "extras": quote = quote with { Extras = true }; break;
            case "rate": quote = quote with { InputPerMillion = 1m }; break;
            case "model": trial.Scope = trial.Scope with { Allowed = Request with { Model = "other" } }; break;
            case "quota": trial.Scope = trial.Scope with { Limits = trial.Scope.Limits! with { DailyQuotaAvailable = false } }; break;
        }
        Assert.False(trial.Run((1, 1), quote));
        Assert.False(trial.Run((2, 1)));
        Assert.Empty(trial.Entries);
        Assert.Equal(0, trial.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_repeated_signal_or_uncertain_cost_never_opens_a_second_attempt(bool measured)
    {
        var trial = new Trial();
        Assert.Equal(measured, trial.Run((1, 1), measured: measured));
        Assert.False(trial.Run((1, 1)));
        Assert.False(trial.Run((2, 1)));
        Assert.Equal(1, trial.Calls);
        Assert.Equal(Movement.Reservation, trial.Entries[0].Kind);
        Assert.Equal(measured ? 2 : 1, trial.Entries.Count);
        Assert.All(trial.Entries, entry => Assert.Equal(Platform, entry.Account));
        Assert.Equal(measured ? 0.027m : 0m, trial.Spent.Amount);
        Assert.Equal(measured ? 0m : 0.027m, trial.Pending.Amount);
    }

    // Entrada total, incluidas instrucciones y esquema. Sin herramientas, caché de pago, títulos ni recargos.
    private sealed record Quote(int Input = 8500, int Output = 1000, decimal InputPerMillion = 2m,
        decimal OutputPerMillion = 10m, bool Extras = false)
    {
        internal Money Maximum => new((Input * InputPerMillion + Output * OutputPerMillion) / 1_000_000m, Usd);
    }

    private enum Movement { Reservation, Charge }

    private sealed class Trial
    {
        private static readonly DateTime Now = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
        private readonly HashSet<(int Sample, int Pass)> _seen = [];
        private bool _stopped;
        public OpenRouterUsageScope Scope { get; set; }
        public Money Spent { get; private set; }
        public Money Pending { get; private set; }
        public int Calls { get; private set; }
        public List<(Movement Kind, OpenRouterUsageAccount Account, Money Amount)> Entries { get; } = [];

        public Trial(decimal spent = 0, decimal pending = 0)
        {
            var actor = new OpenRouterUsageActor(Guid.CreateVersion7(), Access.Platform, null, null, "test");
            Scope = new(actor, Request, true, true, true, new(Guid.CreateVersion7(), null, 1, true),
                new(Platform, actor.UserId, 1, true, true));
            Spent = new(spent, Usd);
            Pending = new(pending, Usd);
        }

        public bool Run((int Sample, int Pass) sample, Quote? quote = null, bool measured = true)
        {
            quote ??= new Quote();
            if (_stopped || Calls >= 36 || quote != new Quote() || !_seen.Add(sample)) return Stop();
            var selected = OpenRouterUsagePolicy.Resolve(Request, Scope);
            if (selected.IsFailure || selected.Value.Account != Platform) return Stop();
            var maximum = quote.Maximum;
            if (Spent.Add(Pending).Add(maximum).Amount > 1m) return Stop();

            var attempt = new OpenRouterUsageAttempt(Guid.CreateVersion7(), Guid.CreateVersion7(), selected.Value);
            var reservation = new OpenRouterUsageReservation(attempt.OperationId, attempt.Binding, null,
                Now.AddMinutes(1), true, true);
            if (OpenRouterReservedUsagePolicy.Revalidate(attempt, OpenRouterUsagePhase.Dispatch,
                Scope, reservation, Now).IsFailure) return Stop();

            Pending = Pending.Add(maximum);
            Entries.Add((Movement.Reservation, reservation.Binding.Account, maximum));
            Calls++;
            if (!measured) return Stop();
            var taken = reservation with { ClaimedAttemptId = attempt.AttemptId };
            Pending = Pending.Subtract(maximum);
            Spent = Spent.Add(maximum);
            Entries.Add((Movement.Charge, taken.Binding.Account, maximum));
            return OpenRouterReservedUsagePolicy.Revalidate(attempt, OpenRouterUsagePhase.Delivery,
                Scope, taken, Now).IsSuccess || Stop();
        }

        private bool Stop()
        {
            _stopped = true;
            return false;
        }
    }
}
