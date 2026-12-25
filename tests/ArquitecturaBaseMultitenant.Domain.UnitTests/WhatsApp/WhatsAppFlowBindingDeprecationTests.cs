using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppFlowBindingDeprecationTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 6, 15, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    [Fact]
    public void Mark_retired_moves_a_published_binding_to_pending_once_and_rejects_one_that_never_published()
    {
        var binding = PublishedBinding();
        Assert.Null(binding.DeprecationState);

        Assert.True(binding.MarkRetired(NowUtc).IsSuccess);
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, binding.DeprecationState);
        Assert.Equal(NowUtc, binding.DeprecationNextCheckAtUtc);

        // Marcarla de nuevo no la saca del estado en que esté.
        var fence = binding.ReserveDeprecation(NowUtc, Lease).Value;
        Assert.True(binding.CompleteDeprecation(fence, WhatsAppFlowDeprecationOutcome.Uncertain, NowUtc.AddSeconds(5)).IsSuccess);
        Assert.True(binding.MarkRetired(NowUtc.AddSeconds(6)).IsSuccess);
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, binding.DeprecationState);

        var draft = NewBinding();
        var result = draft.MarkRetired(NowUtc);
        Assert.True(result.IsFailure);
        Assert.Equal(WhatsAppErrors.FlowBindingStaleFenceCode, result.Error.Code);
        Assert.Null(draft.DeprecationState);
    }

    [Fact]
    public void Reserve_commits_in_flight_with_the_next_turn_and_its_lease_and_a_second_reserve_does_not_take_it()
    {
        var binding = RetiredBinding();

        var first = binding.ReserveDeprecation(NowUtc, Lease);
        Assert.True(first.IsSuccess);
        Assert.Equal(1, first.Value);
        Assert.True(binding.DeprecationInFlight);
        Assert.Equal(NowUtc.Add(Lease), binding.DeprecationLeaseExpiresAtUtc);
        Assert.Equal(NowUtc.Add(Lease), binding.DeprecationNextCheckAtUtc);
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, binding.DeprecationState);

        var second = binding.ReserveDeprecation(NowUtc.AddSeconds(30), Lease);
        Assert.True(second.IsFailure);
        Assert.Equal(WhatsAppErrors.FlowBindingStaleFenceCode, second.Error.Code);
        Assert.Equal(1, binding.DeprecationFence);
    }

    [Fact]
    public void An_old_turn_does_not_write_after_its_lease_expires_or_another_turn_takes_the_binding()
    {
        var binding = RetiredBinding();
        var oldFence = binding.ReserveDeprecation(NowUtc, Lease).Value;

        // Con la reserva vencida, el turno viejo ya no escribe aunque nadie lo haya reemplazado.
        var late = binding.CompleteDeprecation(oldFence, WhatsAppFlowDeprecationOutcome.Deprecated, NowUtc.Add(Lease));
        Assert.True(late.IsFailure);
        Assert.Equal(WhatsAppErrors.FlowBindingStaleFenceCode, late.Error.Code);
        Assert.Null(binding.DeprecatedAtUtc);

        var newFence = binding.ReserveDeprecation(NowUtc.Add(Lease), Lease).Value;
        Assert.Equal(oldFence + 1, newFence);

        var stale = binding.CompleteDeprecation(oldFence, WhatsAppFlowDeprecationOutcome.Deprecated, NowUtc.Add(Lease).AddSeconds(1));
        Assert.True(stale.IsFailure);
        Assert.Equal(WhatsAppErrors.FlowBindingStaleFenceCode, stale.Error.Code);
        Assert.True(binding.DeprecationInFlight);
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, binding.DeprecationState);

        var doneAtUtc = NowUtc.Add(Lease).AddSeconds(2);
        Assert.True(binding.CompleteDeprecation(newFence, WhatsAppFlowDeprecationOutcome.Deprecated, doneAtUtc).IsSuccess);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, binding.DeprecationState);
        Assert.Equal(doneAtUtc, binding.DeprecatedAtUtc);
        Assert.False(binding.DeprecationInFlight);
        Assert.Null(binding.DeprecationLeaseExpiresAtUtc);
        Assert.Null(binding.DeprecationNextCheckAtUtc);

        // El mismo turno no escribe dos veces, y una deprecada no se vuelve a reservar.
        Assert.True(binding.CompleteDeprecation(newFence, WhatsAppFlowDeprecationOutcome.Rejected, doneAtUtc.AddSeconds(1)).IsFailure);
        Assert.True(binding.ReserveDeprecation(doneAtUtc.AddMinutes(1), Lease).IsFailure);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, binding.DeprecationState);
    }

    [Fact]
    public void An_expired_in_flight_becomes_uncertain_and_the_next_turn_keeps_it_uncertain_to_consult_before_repeating()
    {
        var binding = RetiredBinding();
        binding.ReserveDeprecation(NowUtc, Lease);

        Assert.False(binding.ExpireDeprecationLease(NowUtc.Add(Lease).AddTicks(-1)));
        Assert.True(binding.DeprecationInFlight);
        Assert.Equal(WhatsAppFlowDeprecationState.Pending, binding.DeprecationState);

        var expiredAtUtc = NowUtc.Add(Lease);
        Assert.True(binding.ExpireDeprecationLease(expiredAtUtc));
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, binding.DeprecationState);
        Assert.False(binding.DeprecationInFlight);
        Assert.Null(binding.DeprecationLeaseExpiresAtUtc);
        Assert.Equal(expiredAtUtc, binding.DeprecationNextCheckAtUtc);
        Assert.Equal(0, binding.DeprecationFailureCount);
        Assert.False(binding.ExpireDeprecationLease(expiredAtUtc.AddMinutes(1)));

        var fence = binding.ReserveDeprecation(expiredAtUtc, Lease);
        Assert.True(fence.IsSuccess);
        Assert.Equal(2, fence.Value);
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, binding.DeprecationState);

        // Lo que vuelve sin saberse queda «Sin confirmar» sin contar como rechazo, y como es el segundo se mira a los 10 minutos.
        var uncertainAtUtc = expiredAtUtc.AddSeconds(10);
        Assert.True(binding.CompleteDeprecation(fence.Value, WhatsAppFlowDeprecationOutcome.Uncertain, uncertainAtUtc).IsSuccess);
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, binding.DeprecationState);
        Assert.Equal(uncertainAtUtc.AddMinutes(10), binding.DeprecationNextCheckAtUtc);
        Assert.Equal(0, binding.DeprecationFailureCount);
    }

    [Fact]
    public void Reserve_expires_an_abandoned_in_flight_by_itself_before_taking_the_next_turn()
    {
        var binding = RetiredBinding();
        binding.ReserveDeprecation(NowUtc, Lease);

        var next = binding.ReserveDeprecation(NowUtc.Add(Lease), Lease);

        Assert.True(next.IsSuccess);
        Assert.Equal(2, next.Value);
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, binding.DeprecationState);
        Assert.True(binding.DeprecationInFlight);
    }

    [Fact]
    public void Four_rejections_wait_five_fifteen_and_thirty_minutes_and_the_fourth_leaves_it_needing_attention()
    {
        var binding = RetiredBinding();
        var atUtc = NowUtc;
        int[] waits = [5, 15, 30];

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var fence = binding.ReserveDeprecation(atUtc, Lease).Value;
            Assert.True(binding.CompleteDeprecation(fence, WhatsAppFlowDeprecationOutcome.Rejected, atUtc).IsSuccess);

            var wait = TimeSpan.FromMinutes(waits[attempt - 1]);
            Assert.Equal(attempt, binding.DeprecationFailureCount);
            Assert.Equal(WhatsAppFlowDeprecationState.Pending, binding.DeprecationState);
            Assert.Equal(atUtc.Add(wait), binding.DeprecationNextCheckAtUtc);
            Assert.False(binding.DeprecationInFlight);

            // Antes de la espera no se vuelve a intentar.
            Assert.True(binding.ReserveDeprecation(atUtc.Add(wait).AddTicks(-1), Lease).IsFailure);
            atUtc = atUtc.Add(wait);
        }

        var last = binding.ReserveDeprecation(atUtc, Lease).Value;
        Assert.True(binding.CompleteDeprecation(last, WhatsAppFlowDeprecationOutcome.Rejected, atUtc).IsSuccess);

        Assert.Equal(4, binding.DeprecationFailureCount);
        // El tope sale de las esperas: cuatro intentos con tres esperas entre ellos, sin una constante aparte que se desfase.
        Assert.Equal(waits.Length + 1, WhatsAppFlowBinding.MaxDeprecationAttempts);
        Assert.Equal(WhatsAppFlowBinding.MaxDeprecationAttempts, binding.DeprecationFailureCount);
        Assert.Equal(WhatsAppFlowDeprecationState.NeedsAttention, binding.DeprecationState);
        Assert.Null(binding.DeprecationNextCheckAtUtc);
        Assert.Null(binding.DeprecatedAtUtc);
        Assert.True(binding.ReserveDeprecation(atUtc.AddDays(1), Lease).IsFailure);
        Assert.True(binding.MarkRetired(atUtc.AddDays(1)).IsSuccess);
        Assert.Equal(WhatsAppFlowDeprecationState.NeedsAttention, binding.DeprecationState);
    }

    [Fact]
    public void What_is_never_confirmed_waits_twice_as_long_each_time_and_after_three_days_needs_attention()
    {
        var binding = RetiredBinding();
        var atUtc = NowUtc;
        var waits = new List<TimeSpan>();

        while (binding.DeprecationState != WhatsAppFlowDeprecationState.NeedsAttention)
        {
            Assert.True(waits.Count < 100, "An unconfirmed deprecation never ends.");
            var fence = binding.ReserveDeprecation(atUtc, Lease);
            Assert.True(fence.IsSuccess);
            Assert.True(binding.CompleteDeprecation(fence.Value, WhatsAppFlowDeprecationOutcome.Uncertain, atUtc).IsSuccess);
            if (binding.DeprecationNextCheckAtUtc is not { } nextUtc) break;
            Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, binding.DeprecationState);
            Assert.True(binding.ReserveDeprecation(nextUtc.AddTicks(-1), Lease).IsFailure);
            waits.Add(nextUtc - atUtc);
            atUtc = nextUtc;
        }

        Assert.Equal([5, 10, 20, 40, 80, 160, 320, 360, 360], waits.Take(9).Select(wait => wait.TotalMinutes));
        Assert.All(waits.Skip(7), wait => Assert.Equal(TimeSpan.FromHours(6), wait));
        Assert.InRange(atUtc - NowUtc, TimeSpan.FromDays(3), TimeSpan.FromDays(3) + TimeSpan.FromHours(6));
        // «No se pudo» queda a la vista, sin otra mirada ni un rechazo que Meta nunca dio.
        Assert.Equal(WhatsAppFlowDeprecationState.NeedsAttention, binding.DeprecationState);
        Assert.Null(binding.DeprecationNextCheckAtUtc);
        Assert.Null(binding.DeprecatedAtUtc);
        Assert.False(binding.DeprecationInFlight);
        Assert.Equal(0, binding.DeprecationFailureCount);
    }

    [Fact]
    public void A_rejection_in_the_middle_does_not_restart_or_shorten_the_waits_of_what_is_not_confirmed()
    {
        var binding = RetiredBinding();
        var atUtc = Settle(binding, WhatsAppFlowDeprecationOutcome.Uncertain, NowUtc);
        atUtc = Settle(binding, WhatsAppFlowDeprecationOutcome.Uncertain, atUtc);
        Assert.Equal(NowUtc.AddMinutes(15), atUtc);

        atUtc = Settle(binding, WhatsAppFlowDeprecationOutcome.Rejected, atUtc);
        Assert.Equal(NowUtc.AddMinutes(20), atUtc);
        Assert.Equal(1, binding.DeprecationFailureCount);

        Assert.Equal(atUtc.AddMinutes(20), Settle(binding, WhatsAppFlowDeprecationOutcome.Uncertain, atUtc));
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, binding.DeprecationState);
    }

    [Fact]
    public void A_turn_abandoned_every_time_waits_like_one_that_was_never_confirmed_and_ends_needing_attention()
    {
        // Una copia que se cae siempre en el mismo Flow: cada turno abandonado cuenta como uno que no se supo cómo terminó, con las
        // mismas esperas y el mismo plazo, y nunca vuelve antes de que venza su reserva.
        var binding = RetiredBinding();
        var atUtc = NowUtc;
        var waits = new List<TimeSpan>();
        while (binding.ReserveDeprecation(atUtc, Lease).IsSuccess)
        {
            Assert.True(waits.Count < 100, "An abandoned turn is taken forever.");
            var nextUtc = Assert.NotNull(binding.DeprecationNextCheckAtUtc);
            Assert.True(nextUtc >= binding.DeprecationLeaseExpiresAtUtc);
            waits.Add(nextUtc - atUtc);
            atUtc = nextUtc;
        }

        Assert.Equal([5, 10, 20, 40, 80, 160, 320, 360, 360], waits.Take(9).Select(wait => wait.TotalMinutes));
        Assert.InRange(atUtc - NowUtc, TimeSpan.FromDays(3), TimeSpan.FromDays(3) + TimeSpan.FromHours(6) + Lease);
        Assert.Equal(WhatsAppFlowDeprecationState.NeedsAttention, binding.DeprecationState);
        Assert.Null(binding.DeprecationNextCheckAtUtc);
        Assert.False(binding.DeprecationInFlight);
        Assert.False(binding.ExpireDeprecationLease(atUtc.AddDays(1)));
    }

    /// <summary>Reserva un turno, lo cierra con ese resultado y devuelve cuándo toca el siguiente.</summary>
    private static DateTime Settle(WhatsAppFlowBinding binding, WhatsAppFlowDeprecationOutcome outcome, DateTime atUtc)
    {
        var fence = binding.ReserveDeprecation(atUtc, Lease);
        Assert.True(fence.IsSuccess);
        Assert.True(binding.CompleteDeprecation(fence.Value, outcome, atUtc).IsSuccess);
        return Assert.NotNull(binding.DeprecationNextCheckAtUtc);
    }

    [Fact]
    public void A_version_still_in_use_loses_the_date_of_the_previous_api_and_a_marked_one_keeps_its_own()
    {
        var inUse = PublishedBinding();
        Assert.True(inUse.DeferDeprecationCheck(NowUtc.AddMinutes(15), NowUtc).IsSuccess);
        inUse.KeepInUse(NowUtc.AddMinutes(1));
        Assert.Equal((null, null), (inUse.DeprecationState, inUse.DeprecationNextCheckAtUtc));
        Assert.Equal(NowUtc.AddMinutes(1), inUse.UpdatedAtUtc);

        // Sin fecha que sacar no se escribe la fila.
        inUse.KeepInUse(NowUtc.AddMinutes(2));
        Assert.Equal(NowUtc.AddMinutes(1), inUse.UpdatedAtUtc);

        var retired = RetiredBinding();
        retired.KeepInUse(NowUtc.AddMinutes(1));
        Assert.Equal((WhatsAppFlowDeprecationState.Pending, NowUtc), (retired.DeprecationState, retired.DeprecationNextCheckAtUtc));
    }

    [Fact]
    public void Defer_moves_the_next_check_of_a_binding_that_is_not_in_flight()
    {
        var unretired = PublishedBinding();
        Assert.True(unretired.DeferDeprecationCheck(NowUtc.AddMinutes(15), NowUtc).IsSuccess);
        Assert.Equal(NowUtc.AddMinutes(15), unretired.DeprecationNextCheckAtUtc);
        Assert.Null(unretired.DeprecationState);

        var retired = RetiredBinding();
        var lastExpiryUtc = NowUtc.AddHours(3);
        Assert.True(retired.DeferDeprecationCheck(lastExpiryUtc, NowUtc).IsSuccess);
        Assert.True(retired.ReserveDeprecation(NowUtc.AddMinutes(1), Lease).IsFailure);

        var fence = retired.ReserveDeprecation(lastExpiryUtc, Lease).Value;
        var deferred = retired.DeferDeprecationCheck(lastExpiryUtc.AddHours(1), lastExpiryUtc);
        Assert.True(deferred.IsFailure);
        Assert.Equal(WhatsAppErrors.FlowBindingStaleFenceCode, deferred.Error.Code);
        Assert.Equal(fence, retired.DeprecationFence);
    }

    [Theory]
    [InlineData(WhatsAppFlowPublicationStep.Publish)]
    [InlineData(WhatsAppFlowPublicationStep.Verify)]
    public void A_flow_whose_publication_failed_after_asking_to_publish_it_is_retired_unconfirmed_and_can_be_deprecated(
        WhatsAppFlowPublicationStep step)
    {
        // 225: pedir publicarlo y no saber si salió (una publicación que falló o se descartó) deja un Flow que pudo quedar abierto en Meta.
        var binding = NewBinding();
        binding.RecordMetaFlowId("99887766", NowUtc.AddMinutes(-10));
        binding.MarkFailed(step, "flow_publish_uncertain", NowUtc.AddMinutes(-5));
        Assert.True(binding.MayBePublishedInMeta);

        Assert.True(binding.MarkRetired(NowUtc).IsSuccess);
        Assert.Equal(WhatsAppFlowDeprecationState.Uncertain, binding.DeprecationState);

        var fence = binding.ReserveDeprecation(NowUtc, Lease).Value;
        Assert.True(binding.CompleteDeprecation(fence, WhatsAppFlowDeprecationOutcome.Deprecated, NowUtc.AddSeconds(5)).IsSuccess);
        Assert.Equal(WhatsAppFlowDeprecationState.Deprecated, binding.DeprecationState);
        Assert.Equal(NowUtc.AddSeconds(5), binding.DeprecatedAtUtc);
    }

    [Theory]
    [InlineData(WhatsAppFlowPublicationStep.Create, true)]
    [InlineData(WhatsAppFlowPublicationStep.Upload, true)]
    [InlineData(WhatsAppFlowPublicationStep.Validate, true)]
    [InlineData(WhatsAppFlowPublicationStep.Publish, false)]
    public void A_flow_that_never_asked_to_be_published_or_never_reached_meta_has_nothing_to_retire(
        WhatsAppFlowPublicationStep step, bool withFlowId)
    {
        var binding = NewBinding();
        if (withFlowId) binding.RecordMetaFlowId("99887766", NowUtc.AddMinutes(-10));
        binding.MarkFailed(step, "flow_validation_failed", NowUtc.AddMinutes(-5));
        Assert.False(binding.MayBePublishedInMeta);

        var result = binding.MarkRetired(NowUtc);
        Assert.True(result.IsFailure);
        Assert.Equal(WhatsAppErrors.FlowBindingStaleFenceCode, result.Error.Code);
        Assert.Null(binding.DeprecationState);
    }

    private static WhatsAppFlowBinding RetiredBinding()
    {
        var binding = PublishedBinding();
        Assert.True(binding.MarkRetired(NowUtc).IsSuccess);
        return binding;
    }

    private static WhatsAppFlowBinding PublishedBinding()
    {
        var binding = NewBinding();
        binding.RecordMetaFlowId("99887766", NowUtc.AddMinutes(-10));
        binding.MarkPublished(NowUtc.AddMinutes(-10));
        return binding;
    }

    private static WhatsAppFlowBinding NewBinding() => WhatsAppFlowBinding.Create(
        Guid.NewGuid(),
        Guid.NewGuid(),
        "1234567890",
        "Visita · v1 · ab63a1f9",
        WhatsAppFlowLimits.Profile,
        new string('a', 64),
        """{"profile":"flow-static-7.3-r9","fields":[]}""",
        NowUtc.AddMinutes(-20));
}
