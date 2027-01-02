using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Messaging;

/// <summary>
/// Comprueba el ciclo de un mensaje encolado, los reintentos, lo «Sin confirmar» y lo que vence (ADR 0066). Evita reenviar
/// mensajes enviados o dudosos, o exponer el payload en texto.
/// </summary>
public sealed class OutboxMessageTests
{
    private static readonly DateTime NowUtc = new(2026, 9, 29, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultDeadlineUtc = NowUtc.AddDays(1);

    [Theory]
    [InlineData(0, 60, true, true)]
    [InlineData(0, 60, false, false)]
    [InlineData(0, 0, true, false)]
    [InlineData(30, 60, true, false)]
    [InlineData(29, 29, true, false)]
    public void Only_a_deferred_live_reply_under_its_current_lease_remembers_a_pause(
        int elapsed, int deadline, bool ownsLease, bool paused)
    {
        var message = EnqueueDefault("test", "cipher");
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc, TimeSpan.FromSeconds(30), 3));
        Assert.Equal(ownsLease, message.TryComplete(ownsLease ? lease : Guid.NewGuid(), OutboxAttemptOutcome.Deferred,
            null, "Delivery.TechnicalPause", NowUtc.AddSeconds(elapsed), TimeSpan.FromSeconds(15), 3,
            pausedReplyExpiresAtUtc: NowUtc.AddSeconds(deadline)));
        Assert.Equal(paused, message.DeferredForPause == true);
        if (!ownsLease) return;
        Assert.Equal(0, message.Attempts);
        Assert.True(message.TryExpire(DefaultDeadlineUtc));
        Assert.Equal(OutboxMessage.ExpiredCode, message.LastErrorCode);
        Assert.Equal(paused, message.DeferredForPause == true);
    }

    [Fact]
    public void An_ordinary_deferral_does_not_mark_a_pause_even_with_the_same_code()
    {
        var message = EnqueueDefault("test", "cipher");
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc, TimeSpan.FromSeconds(30), 3));
        Assert.True(message.TryComplete(lease, OutboxAttemptOutcome.Deferred, null, "Delivery.TechnicalPause",
            NowUtc, TimeSpan.FromSeconds(15), 3));
        Assert.Null(message.DeferredForPause);
    }

    [Theory]
    [InlineData(29, true, true)]
    [InlineData(30, true, false)]
    [InlineData(29, false, false)]
    public void A_rejection_code_alone_does_not_prove_the_transport_was_never_called(
        int elapsed, bool beforeSend, bool recorded)
    {
        var message = EnqueueDefault("test", "cipher");
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc, TimeSpan.FromSeconds(30), 3));
        Assert.True(message.TryComplete(lease, OutboxAttemptOutcome.Rejected, null, "Delivery.WindowClosed",
            NowUtc.AddSeconds(elapsed), TimeSpan.FromSeconds(1), 3, expiredBeforeSend: beforeSend));
        Assert.Equal(recorded, message.ExpiredBeforeSend == true);
        Assert.Null(message.DeferredForPause);
        Assert.Equal("Delivery.WindowClosed", message.LastErrorCode);
    }

    private static OutboxMessage EnqueueDefault(
        string channel,
        string encryptedPayload,
        DateTime? nowUtc = null,
        DateTime? notBeforeUtc = null)
    {
        var created = nowUtc ?? NowUtc;
        return OutboxMessage.Enqueue(
            channel,
            encryptedPayload,
            created,
            discardAfterUtc: (notBeforeUtc ?? created).AddDays(1),
            notBeforeUtc: notBeforeUtc);
    }

    [Fact]
    public void Enqueued_message_is_due_and_does_not_expose_payload_in_text()
    {
        const string secret = "protected-code-123456";

        var message = EnqueueDefault(OutboxChannel.Email, secret);

        Assert.Equal(OutboxChannel.Email, message.Channel);
        Assert.Equal(secret, message.EncryptedPayload);
        Assert.Equal(OutboxStatus.Pending, message.Status);
        Assert.Equal(NowUtc, message.NextAttemptAtUtc);
        Assert.True(message.IsDue(NowUtc));
        Assert.DoesNotContain(secret, message.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Sent_message_is_not_dispatched_again()
    {
        var message = EnqueueDefault(OutboxChannel.Email, "encrypted");

        message.MarkSent(NowUtc.AddMinutes(1));

        Assert.Equal(OutboxStatus.Sent, message.Status);
        Assert.Equal(NowUtc.AddMinutes(1), message.SentAtUtc);
        Assert.False(message.IsDue(NowUtc.AddHours(1)));
        Assert.Equal(string.Empty, message.EncryptedPayload);
    }

    [Fact]
    public void Failed_message_retries_with_exponential_backoff_until_limit()
    {
        var message = EnqueueDefault(OutboxChannel.Email, "encrypted");
        var delay = TimeSpan.FromMinutes(1);

        message.RecordFailure(NowUtc, delay, 3);
        Assert.Equal(OutboxStatus.Pending, message.Status);
        Assert.Equal(1, message.Attempts);
        Assert.Equal(NowUtc.AddMinutes(1), message.NextAttemptAtUtc);
        Assert.False(message.IsDue(NowUtc.AddSeconds(30)));
        Assert.True(message.IsDue(NowUtc.AddMinutes(1)));

        message.RecordFailure(NowUtc.AddMinutes(1), delay, 3);
        Assert.Equal(NowUtc.AddMinutes(3), message.NextAttemptAtUtc);

        message.RecordFailure(NowUtc.AddMinutes(3), delay, 3);
        Assert.Equal(OutboxStatus.Failed, message.Status);
        Assert.Equal(3, message.Attempts);
        Assert.Null(message.NextAttemptAtUtc);
        Assert.False(message.IsDue(NowUtc.AddYears(1)));
        Assert.Equal(string.Empty, message.EncryptedPayload);
    }

    [Fact]
    public void An_abandoned_lease_becomes_uncertain_and_is_never_claimed_again()
    {
        var message = EnqueueDefault("email", "encrypted");
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(first, NowUtc, TimeSpan.FromMinutes(5), 3));
        Assert.Equal(OutboxClaimResult.NotDue, message.TryClaim(second, NowUtc.AddMinutes(1), TimeSpan.FromMinutes(5), 3));

        Assert.Equal(OutboxClaimResult.Interrupted, message.TryClaim(second, NowUtc.AddMinutes(5), TimeSpan.FromMinutes(5), 3));

        Assert.Equal(OutboxStatus.Uncertain, message.Status);
        Assert.Equal(OutboxMessage.InterruptedCode, message.LastErrorCode);
        Assert.Equal(1, message.Attempts);
        Assert.Null(message.NextAttemptAtUtc);
        Assert.Null(message.LeaseId);
        Assert.Empty(message.EncryptedPayload);
        Assert.False(message.IsDue(NowUtc.AddYears(1)));
        Assert.Equal(OutboxClaimResult.NotDue, message.TryClaim(Guid.NewGuid(), NowUtc.AddYears(1), TimeSpan.FromMinutes(5), 3));
        // El resultado tardío del intento abandonado no lo revive ni lo da por enviado.
        Assert.False(message.TryComplete(first, OutboxAttemptOutcome.Accepted, "late", null, NowUtc.AddMinutes(6), TimeSpan.FromSeconds(30), 3));
        Assert.Equal(OutboxStatus.Uncertain, message.Status);
        // Cancelar (la baja de la cuenta) no cambia lo que ya terminó.
        message.Cancel(NowUtc.AddDays(1));
        Assert.Equal(OutboxStatus.Uncertain, message.Status);
    }

    [Fact]
    public void Old_completion_cannot_resurrect_a_sent_message()
    {
        var message = EnqueueDefault("email", "encrypted");
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc, TimeSpan.FromMinutes(5), 3));
        Assert.False(message.TryComplete(Guid.NewGuid(), OutboxAttemptOutcome.Accepted, "other", null, NowUtc, TimeSpan.FromSeconds(30), 3));
        Assert.True(message.TryComplete(lease, OutboxAttemptOutcome.Accepted, "receipt", null, NowUtc.AddMinutes(1), TimeSpan.FromSeconds(30), 3));
        Assert.Equal("receipt", message.ProviderMessageId);
        Assert.False(message.TryComplete(lease, OutboxAttemptOutcome.Retry, null, "Transport.Failed", NowUtc.AddMinutes(2), TimeSpan.FromSeconds(30), 3));
        Assert.Equal(OutboxStatus.Sent, message.Status);
        Assert.Empty(message.EncryptedPayload);
    }

    [Theory]
    [InlineData(OutboxAttemptOutcome.Retry, OutboxStatus.Pending)]
    [InlineData(OutboxAttemptOutcome.Rejected, OutboxStatus.Failed)]
    [InlineData(OutboxAttemptOutcome.Uncertain, OutboxStatus.Uncertain)]
    public void Each_outcome_of_an_attempt_has_its_transition(OutboxAttemptOutcome outcome, OutboxStatus expected)
    {
        var message = EnqueueDefault("email", "encrypted");
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc, TimeSpan.FromMinutes(5), 3));

        Assert.True(message.TryComplete(lease, outcome, null, "Email.Smtp.Code", NowUtc.AddSeconds(10), TimeSpan.FromSeconds(30), 3));

        Assert.Equal(expected, message.Status);
        Assert.Equal("Email.Smtp.Code", message.LastErrorCode);
        Assert.Null(message.LeaseId);
        if (expected == OutboxStatus.Pending)
        {
            Assert.Equal(NowUtc.AddSeconds(40), message.NextAttemptAtUtc);
            Assert.Equal("encrypted", message.EncryptedPayload);
            Assert.Equal(OutboxClaimResult.NotDue, message.TryClaim(Guid.NewGuid(), NowUtc.AddSeconds(39), TimeSpan.FromMinutes(5), 3));
            Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(Guid.NewGuid(), NowUtc.AddSeconds(40), TimeSpan.FromMinutes(5), 3));
        }
        else
        {
            Assert.Null(message.NextAttemptAtUtc);
            Assert.Empty(message.EncryptedPayload);
            Assert.False(message.IsDue(NowUtc.AddYears(1)));
        }
    }

    [Fact]
    public void A_retry_on_the_last_attempt_fails()
    {
        var message = EnqueueDefault("email", "encrypted");
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc, TimeSpan.FromMinutes(5), 1));
        Assert.True(message.TryComplete(lease, OutboxAttemptOutcome.Retry, null, "Email.Smtp.NotSent", NowUtc, TimeSpan.FromSeconds(30), 1));
        Assert.Equal(OutboxStatus.Failed, message.Status);
        Assert.Null(message.NextAttemptAtUtc);
        Assert.Empty(message.EncryptedPayload);
    }

    [Fact]
    public void Release_gives_the_claim_back_without_spending_the_attempt()
    {
        var message = EnqueueDefault("email", "encrypted");
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc, TimeSpan.FromMinutes(5), 3));
        Assert.False(message.TryRelease(Guid.NewGuid()));

        Assert.True(message.TryRelease(lease));

        Assert.Equal(OutboxStatus.Pending, message.Status);
        Assert.Equal(0, message.Attempts);
        Assert.Null(message.LeaseId);
        Assert.True(message.IsDue(NowUtc));
        Assert.False(message.TryRelease(lease));
        Assert.False(message.TryComplete(lease, OutboxAttemptOutcome.Accepted, "late", null, NowUtc, TimeSpan.FromSeconds(30), 3));
    }

    [Fact]
    public void A_deferred_attempt_waits_its_turn_without_spending_the_attempt()
    {
        var message = EnqueueDefault("whatsapp", "encrypted");
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc, TimeSpan.FromMinutes(5), 1));

        Assert.True(message.TryComplete(lease, OutboxAttemptOutcome.Deferred, null, "WhatsApp.Broadcast.ModuleOff", NowUtc,
            TimeSpan.FromSeconds(30), 1));

        Assert.Equal((OutboxStatus.Pending, 0, (Guid?)null), (message.Status, message.Attempts, message.LeaseId));
        Assert.Equal("encrypted", message.EncryptedPayload);
        Assert.False(message.IsDue(NowUtc.AddSeconds(29)));
        Assert.True(message.IsDue(NowUtc.AddSeconds(30)));
        // Con un solo intento, postergarlo no lo agota: la reserva siguiente todavía puede mandarlo.
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(Guid.NewGuid(), NowUtc.AddSeconds(30), TimeSpan.FromMinutes(5), 1));
    }

    [Fact]
    public void Withdraw_takes_out_only_what_is_waiting_without_a_claim()
    {
        var waiting = EnqueueDefault("whatsapp", "encrypted");
        Assert.True(waiting.TryWithdraw(NowUtc));
        Assert.Equal((OutboxStatus.Cancelled, OutboxMessage.WithdrawnCode, (DateTime?)null), (waiting.Status, waiting.LastErrorCode, waiting.NextAttemptAtUtc));
        Assert.Empty(waiting.EncryptedPayload);
        Assert.False(waiting.TryWithdraw(NowUtc));

        // Lo reservado pudo haber llegado al transporte, y lo enviado ya terminó.
        var claimed = EnqueueDefault("whatsapp", "encrypted");
        Assert.Equal(OutboxClaimResult.Claimed, claimed.TryClaim(Guid.NewGuid(), NowUtc, TimeSpan.FromMinutes(5), 3));
        Assert.False(claimed.TryWithdraw(NowUtc));
        Assert.Equal(OutboxStatus.Pending, claimed.Status);
        var sent = EnqueueDefault("whatsapp", "encrypted");
        sent.MarkSent(NowUtc);
        Assert.False(sent.TryWithdraw(NowUtc));
        Assert.Equal(OutboxStatus.Sent, sent.Status);

        // Lo que espera un reintento todavía no salió.
        var retrying = EnqueueDefault("whatsapp", "encrypted");
        retrying.RecordFailure(NowUtc, TimeSpan.FromSeconds(30), 3);
        Assert.True(retrying.TryWithdraw(NowUtc));
    }

    /// <summary>ADR 0062: el plazo de la purga cuenta desde el cierre, así que cada forma de terminar anota su hora.</summary>
    [Fact]
    public void Every_way_to_finish_keeps_when_it_closed()
    {
        var closedAtUtc = NowUtc.AddHours(3);
        var retryDelay = TimeSpan.FromSeconds(30);
        var ways = new Dictionary<string, OutboxMessage>
        {
            ["sent"] = Finished(message => message.MarkSent(closedAtUtc)),
            ["accepted"] = Completed(OutboxAttemptOutcome.Accepted, closedAtUtc),
            ["uncertain"] = Completed(OutboxAttemptOutcome.Uncertain, closedAtUtc),
            ["rejected"] = Completed(OutboxAttemptOutcome.Rejected, closedAtUtc),
            ["revoked"] = Completed(OutboxAttemptOutcome.Rejected, closedAtUtc, OutboxMessage.RevokedCode),
            ["last retry"] = Completed(OutboxAttemptOutcome.Retry, closedAtUtc, maxAttempts: 1),
            ["last failure"] = Finished(message => message.RecordFailure(closedAtUtc, retryDelay, 1)),
            ["cancelled"] = Finished(message => message.Cancel(closedAtUtc)),
            ["withdrawn"] = Finished(message => Assert.True(message.TryWithdraw(closedAtUtc))),
            ["interrupted"] = Finished(message =>
            {
                Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(Guid.NewGuid(), NowUtc, TimeSpan.FromMinutes(5), 3));
                Assert.Equal(OutboxClaimResult.Interrupted, message.TryClaim(Guid.NewGuid(), closedAtUtc, TimeSpan.FromMinutes(5), 3));
            }),
            ["expired"] = Finished(message => Assert.True(message.TryExpire(closedAtUtc)), NowUtc.AddMinutes(10)),
            ["exhausted"] = Finished(message =>
            {
                message.RecordFailure(NowUtc, retryDelay, 5);
                Assert.Equal(OutboxClaimResult.Exhausted, message.TryClaim(Guid.NewGuid(), closedAtUtc, TimeSpan.FromMinutes(5), 1));
            }),
        };

        Assert.All(ways, way => Assert.Equal((way.Key, (DateTime?)closedAtUtc), (way.Key, way.Value.ClosedAtUtc)));

        static OutboxMessage Finished(Action<OutboxMessage> finish, DateTime? discardAfterUtc = null)
        {
            var message = OutboxMessage.Enqueue("email", "encrypted", NowUtc, discardAfterUtc: discardAfterUtc ?? DefaultDeadlineUtc);
            finish(message);
            return message;
        }

        static OutboxMessage Completed(OutboxAttemptOutcome outcome, DateTime nowUtc, string? code = null, int maxAttempts = 3) =>
            Finished(message =>
            {
                var lease = Guid.NewGuid();
                Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc, TimeSpan.FromHours(6), maxAttempts));
                Assert.True(message.TryComplete(lease, outcome, null, code, nowUtc, TimeSpan.FromSeconds(30), maxAttempts));
            });
    }

    [Fact]
    public void What_can_still_go_out_has_no_closing_date()
    {
        var retrying = EnqueueDefault("email", "encrypted");
        retrying.RecordFailure(NowUtc, TimeSpan.FromSeconds(30), 3);
        var released = EnqueueDefault("email", "encrypted");
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, released.TryClaim(lease, NowUtc, TimeSpan.FromMinutes(5), 3));
        Assert.Null(released.ClosedAtUtc);
        Assert.True(released.TryRelease(lease));

        Assert.All([EnqueueDefault("email", "encrypted"), retrying, released], message => Assert.Null(message.ClosedAtUtc));
    }

    /// <summary>La baja de una cuenta cancela también lo que ya había fallado para siempre: su plazo no vuelve a empezar.</summary>
    [Fact]
    public void Cancelling_what_had_already_failed_does_not_move_its_closing_date()
    {
        var failed = EnqueueDefault("email", "encrypted");
        failed.RecordFailure(NowUtc, TimeSpan.FromSeconds(30), 1);

        failed.Cancel(NowUtc.AddDays(20));

        Assert.Equal((OutboxStatus.Cancelled, (DateTime?)NowUtc), (failed.Status, failed.ClosedAtUtc));
    }

    [Fact]
    public void Expired_message_is_discarded_without_being_claimed()
    {
        var message = OutboxMessage.Enqueue("email", "encrypted", NowUtc, discardAfterUtc: NowUtc.AddMinutes(10));
        Assert.Equal(OutboxClaimResult.Expired, message.TryClaim(Guid.NewGuid(), NowUtc.AddMinutes(10), TimeSpan.FromMinutes(5), 3));
        Assert.Equal(OutboxStatus.Failed, message.Status);
        Assert.Equal(OutboxMessage.ExpiredCode, message.LastErrorCode);
        Assert.Equal(0, message.Attempts);
        Assert.Null(message.NextAttemptAtUtc);
        Assert.Empty(message.EncryptedPayload);

        var fresh = OutboxMessage.Enqueue("email", "encrypted", NowUtc, discardAfterUtc: NowUtc.AddMinutes(10));
        Assert.Equal(OutboxClaimResult.Claimed, fresh.TryClaim(Guid.NewGuid(), NowUtc.AddMinutes(9), TimeSpan.FromMinutes(5), 3));
    }

    [Fact]
    public void Enqueue_keeps_ordering_priority_and_deadline()
    {
        var key = new string('a', OutboxMessage.OrderingKeyMaxLength);
        var message = OutboxMessage.Enqueue("whatsapp", "encrypted", NowUtc, null, key, OutboxPriority.Reply, NowUtc.AddMinutes(5));
        Assert.Equal(key, message.OrderingKey);
        Assert.Equal(OutboxPriority.Reply, message.Priority);
        Assert.Equal(NowUtc.AddMinutes(5), message.DiscardAfterUtc);
        Assert.Equal(OutboxPriority.Notice, EnqueueDefault("email", "encrypted").Priority);
        Assert.Throws<ArgumentException>(() => OutboxMessage.Enqueue("email", "encrypted", NowUtc, discardAfterUtc: null));
        Assert.Throws<ArgumentException>(() => OutboxMessage.Enqueue("email", "encrypted", NowUtc, orderingKey: key + "a", discardAfterUtc: DefaultDeadlineUtc));
        Assert.Throws<ArgumentException>(() => OutboxMessage.Enqueue("email", "encrypted", NowUtc,
            discardAfterUtc: new DateTime(2026, 9, 29, 12, 0, 0, DateTimeKind.Local)));
    }

    [Fact]
    public void Cancel_and_exhausted_attempts_clear_payload_and_prevent_completion()
    {
        var message = EnqueueDefault("email", "encrypted");
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc, TimeSpan.FromMinutes(5), 1));
        message.Cancel(NowUtc);
        Assert.False(message.TryComplete(lease, OutboxAttemptOutcome.Accepted, "receipt", null, NowUtc.AddMinutes(1), TimeSpan.FromSeconds(30), 1));
        Assert.Equal(OutboxStatus.Cancelled, message.Status);
        Assert.Empty(message.EncryptedPayload);
        // Una versión con un tope más bajo no le da otro intento.
        var retried = EnqueueDefault("email", "encrypted");
        retried.RecordFailure(NowUtc, TimeSpan.FromSeconds(30), 5);
        Assert.Equal(OutboxClaimResult.Exhausted, retried.TryClaim(Guid.NewGuid(), NowUtc.AddMinutes(1), TimeSpan.FromMinutes(5), 1));
        Assert.Equal(OutboxStatus.Failed, retried.Status);
        Assert.Null(retried.NextAttemptAtUtc);
        Assert.Empty(retried.EncryptedPayload);
    }

    [Fact]
    public void Cancelling_a_claimed_message_releases_the_claim()
    {
        var message = EnqueueDefault("email", "encrypted");
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(Guid.NewGuid(), NowUtc, TimeSpan.FromMinutes(5), 3));

        message.Cancel(NowUtc);

        Assert.Equal((OutboxStatus.Cancelled, (Guid?)null, (DateTime?)null),
            (message.Status, message.LeaseId, message.LeaseExpiresAtUtc));
    }

    [Fact]
    public void Enqueue_with_future_not_before_defers_due_time_and_clamps_past_values()
    {
        var future = NowUtc.AddSeconds(3);
        var scheduled = EnqueueDefault("whatsapp", "encrypted", notBeforeUtc: future);
        Assert.Equal(future, scheduled.NextAttemptAtUtc);
        Assert.False(scheduled.IsDue(NowUtc));
        Assert.True(scheduled.IsDue(future));

        var past = EnqueueDefault("whatsapp", "encrypted", notBeforeUtc: NowUtc.AddSeconds(-5));
        Assert.Equal(NowUtc, past.NextAttemptAtUtc);
        Assert.True(past.IsDue(NowUtc));

        var local = new DateTime(2026, 9, 29, 12, 0, 5, DateTimeKind.Local);
        Assert.Throws<ArgumentException>(() => OutboxMessage.Enqueue("whatsapp", "encrypted", NowUtc, discardAfterUtc: DefaultDeadlineUtc, notBeforeUtc: local));
    }

    [Fact]
    public void Deferred_completion_uses_explicit_delay_without_spending_attempts()
    {
        var message = EnqueueDefault("whatsapp", "encrypted");
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc, TimeSpan.FromMinutes(5), 3));

        Assert.True(message.TryComplete(lease, OutboxAttemptOutcome.Deferred, null, "WhatsApp.Broadcast.RateLimited",
            NowUtc, TimeSpan.FromSeconds(30), 3, TimeSpan.FromMilliseconds(450)));
        Assert.Equal(OutboxStatus.Pending, message.Status);
        Assert.Equal(0, message.Attempts);
        Assert.Equal("WhatsApp.Broadcast.RateLimited", message.LastErrorCode);
        Assert.Equal(NowUtc.AddMilliseconds(450), message.NextAttemptAtUtc);

        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, NowUtc.AddSeconds(1), TimeSpan.FromMinutes(5), 3));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            message.TryComplete(lease, OutboxAttemptOutcome.Deferred, null, "WhatsApp.Broadcast.RateLimited",
                NowUtc.AddSeconds(1), TimeSpan.FromSeconds(30), 3, TimeSpan.FromMilliseconds(-1)));
    }

    [Fact]
    public void Outbox_instants_must_be_utc()
    {
        var local = new DateTime(2026, 9, 29, 12, 0, 0, DateTimeKind.Local);

        Assert.Throws<ArgumentException>(() => OutboxMessage.Enqueue(OutboxChannel.Email, "encrypted", local, discardAfterUtc: DefaultDeadlineUtc));
        Assert.Throws<ArgumentException>(() => EnqueueDefault("email", "encrypted").Cancel(local));
        Assert.Throws<ArgumentException>(() => EnqueueDefault("email", "encrypted").TryWithdraw(local));
    }
}
