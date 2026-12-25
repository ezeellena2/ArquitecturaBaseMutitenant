using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

/// <summary>
/// B6 de la E11: el nombre de Meta sale del que escribe la persona; los datos del texto van numerados desde {{1}} sin saltear
/// ninguno; una difusión se cancela solo mientras está programada; un destinatario pasa de enviado a respondió o a baja.
/// </summary>
public sealed class WhatsAppTemplateAndBroadcastTests
{
    private static readonly DateTime Now = new(2026, 10, 14, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("Promo de Otoño", "promo_de_otono")]
    [InlineData("  ¡Turno confirmado! ", "turno_confirmado")]
    [InlineData("Aviso 2", "aviso_2")]
    [InlineData("¡¡¡", null)]
    public void The_Meta_name_is_lowercase_without_accents_and_with_underscores(string name, string? expected) =>
        Assert.Equal(expected, WhatsAppTemplateBase.ToMetaName(name));

    [Theory]
    [InlineData("Hola", 0)]
    [InlineData("Hola {{1}}, tu turno es el {{2}}", 2)]
    [InlineData("{{1}} y otra vez {{1}}", 1)]
    [InlineData("Hola {{2}}", -1)]
    [InlineData("{{1}} {{3}}", -1)]
    public void Placeholders_count_only_when_numbered_from_one_without_gaps(string body, int expected) =>
        Assert.Equal(expected, WhatsAppTemplateBase.Placeholders(body));

    [Fact]
    public void A_template_keeps_its_name_its_culture_and_renders_its_values()
    {
        var template = WhatsAppTemplate.Create("Aviso de turno", "es-AR", WhatsAppTemplateCategory.Utility, "Tu turno es el {{1}}.",
            [new WhatsAppTemplateVariable("fecha", "lunes")]);
        Assert.Equal(("Aviso de turno", "aviso_de_turno", "es-AR", "es_AR", false),
            (template.Name, template.MetaName, template.Language, template.MetaLanguage, template.SendsUnsubscribeButton));
        Assert.True(WhatsAppTemplate.Create("Promo", "es-AR", WhatsAppTemplateCategory.Marketing, "Hola", []).SendsUnsubscribeButton);
        Assert.False(PlatformWhatsAppTemplate.Create("Seguimiento", "es-AR", "Hola", []).SendsUnsubscribeButton);
        Assert.Equal("Tu turno es el lunes 20.", WhatsAppTemplateBase.Render(template.Body, ["lunes 20"]));
        Assert.Throws<ArgumentException>(() => WhatsAppTemplate.Create("Sin datos", "es-AR", WhatsAppTemplateCategory.Utility, "Hola {{1}}", []));
    }

    [Fact]
    public void A_broadcast_is_cancelled_only_while_scheduled_and_is_due_when_its_time_comes()
    {
        var later = Broadcast(Now.AddHours(1));
        Assert.False(later.IsDue(Now));
        Assert.True(later.IsDue(Now.AddHours(1)));
        Assert.True(later.Cancel().IsSuccess);
        Assert.Equal(WhatsAppErrors.BroadcastNotCancellableCode, later.Cancel().Error.Code);

        var now = Broadcast(null);
        Assert.True(now.IsDue(Now));
        now.Start(Now);
        Assert.Equal(WhatsAppErrors.BroadcastNotCancellableCode, now.Cancel().Error.Code);
        now.Finish(Now);
        Assert.Equal((WhatsAppBroadcastStatus.Sent, Now), (now.Status, now.SentAtUtc));
        Assert.False(now.IsDue(Now));
    }

    [Fact]
    public void A_broadcast_name_takes_up_to_the_short_name_limit()
    {
        var longest = new string('a', TextLimits.ShortName);

        Assert.Equal(longest, Broadcast(null, longest).Name);
        Assert.Equal("name", Assert.Throws<ArgumentException>(() => Broadcast(null, longest + "a")).ParamName);
    }

    [Fact]
    public void A_recipient_replies_or_unsubscribes_only_after_it_was_sent()
    {
        var recipient = WhatsAppBroadcastRecipient.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), PhoneNumber.Create("+5491155550000").Value, Now);
        recipient.MarkReplied(Now);
        Assert.Equal(WhatsAppRecipientStatus.Pending, recipient.Status);
        recipient.MarkSent(Guid.CreateVersion7(), Now);
        recipient.MarkReplied(Now.AddMinutes(1));
        Assert.Equal(WhatsAppRecipientStatus.Replied, recipient.Status);
        recipient.MarkUnsubscribed(Now.AddMinutes(2));
        Assert.Equal(WhatsAppRecipientStatus.Unsubscribed, recipient.Status);
        recipient.Fail("WhatsApp.Send.Rejected", Now.AddMinutes(3));
        Assert.Equal(WhatsAppRecipientStatus.Unsubscribed, recipient.Status);
    }

    [Fact]
    public void A_recipient_whose_message_left_the_queue_goes_back_to_pending_and_the_broadcast_reopens()
    {
        var broadcast = Broadcast(null);
        broadcast.Reopen();
        Assert.Equal(WhatsAppBroadcastStatus.Scheduled, broadcast.Status);
        broadcast.Start(Now);
        broadcast.Finish(Now.AddMinutes(1));
        broadcast.Reopen();
        Assert.Equal((WhatsAppBroadcastStatus.Sending, (DateTime?)null), (broadcast.Status, broadcast.SentAtUtc));
        Assert.True(broadcast.IsDue(Now.AddMinutes(2)));

        var recipient = WhatsAppBroadcastRecipient.Create(broadcast.Id, Guid.CreateVersion7(), PhoneNumber.Create("+5491155550000").Value, Now);
        recipient.MarkSent(Guid.CreateVersion7(), Now);
        recipient.MarkReplied(Now.AddMinutes(1));
        recipient.ReturnToPending(Now.AddMinutes(2));
        Assert.Equal((WhatsAppRecipientStatus.Pending, (Guid?)null, (DateTime?)null, Now.AddMinutes(2)),
            (recipient.Status, recipient.OutboxMessageId, recipient.SentAtUtc, recipient.ChangedAtUtc));

        // Lo que ya terminó por su cuenta (se dio de baja o falló) no vuelve.
        recipient.MarkSent(Guid.CreateVersion7(), Now.AddMinutes(3));
        recipient.MarkUnsubscribed(Now.AddMinutes(4));
        recipient.ReturnToPending(Now.AddMinutes(5));
        Assert.Equal(WhatsAppRecipientStatus.Unsubscribed, recipient.Status);
    }

    /// <summary>
    /// Un fallo temporal que Meta avisa por el webhook llega después de aceptar el envío (200 con su wamid): no es que no nos
    /// pudimos comunicar con WhatsApp (KAN-15). Al enviar, esos mismos códigos se reintentan y siguen siendo «Unavailable».
    /// </summary>
    [Theory]
    [InlineData(131000)]
    [InlineData(131016)]
    [InlineData(2)]
    [InlineData(133004)]
    [InlineData(131057)]
    public void A_temporary_failure_reported_by_webhook_says_whatsapp_accepted_the_message_first(int code)
    {
        Assert.Equal("WhatsApp.Send.FailedAfterAccepted", WhatsAppSendFailures.ForWebhookError(code));
        Assert.Contains("WhatsApp.Send.FailedAfterAccepted", WhatsAppSendFailures.All);
        Assert.Equal(WhatsAppSendFailures.Unavailable, WhatsAppSendFailures.ForMetaError(code, serverError: true));
    }

    [Fact]
    public void A_failed_status_webhook_maps_meta_codes_and_updates_a_sent_recipient()
    {
        Assert.Equal(WhatsAppSendFailures.MarketingLimit, WhatsAppSendFailures.ForWebhookError(131049));
        Assert.Equal(WhatsAppSendFailures.Undeliverable, WhatsAppSendFailures.ForWebhookError(131026));
        Assert.Equal(WhatsAppSendFailures.Rejected, WhatsAppSendFailures.ForWebhookError(null));

        var recipient = WhatsAppBroadcastRecipient.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), PhoneNumber.Create("+5491155550000").Value, Now);
        recipient.ApplyDeliveryFailure(WhatsAppSendFailures.MarketingLimit, Now.AddMinutes(1));
        Assert.Equal((WhatsAppRecipientStatus.Pending, (string?)null), (recipient.Status, recipient.FailureReason));

        recipient.MarkSent(Guid.CreateVersion7(), Now.AddMinutes(2));
        recipient.ApplyDeliveryFailure(WhatsAppSendFailures.MarketingLimit, Now.AddMinutes(3));
        Assert.Equal((WhatsAppRecipientStatus.Failed, WhatsAppSendFailures.MarketingLimit, Now.AddMinutes(3)),
            (recipient.Status, recipient.FailureReason, recipient.ChangedAtUtc));

        recipient.ApplyDeliveryFailure(WhatsAppSendFailures.Undeliverable, Now.AddMinutes(4));
        Assert.Equal(WhatsAppSendFailures.MarketingLimit, recipient.FailureReason);
    }

    [Fact]
    public void Reconnecting_an_active_channel_keeps_its_identity_and_preserves_operator_consultations_choice()
    {
        var organizationId = Guid.CreateVersion7();
        var companyId = Guid.CreateVersion7();
        var channel = WhatsAppChannel.Connect(organizationId, null, "pn-1", "waba-1", PhoneNumber.Create("+5491155550001").Value,
            "Viejo", coexistence: false, hasPayment: false, WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", Now);
        var originalId = channel.Id;

        channel.Reconnect(companyId, "waba-2", PhoneNumber.Create("+5491155550002").Value, " Nuevo ", coexistence: true, hasPayment: true);

        Assert.Equal(originalId, channel.Id);
        Assert.Equal(Now, channel.ConnectedAtUtc);
        Assert.Equal((companyId, "waba-2", "+5491155550002", "Nuevo", true, WhatsAppNumberStatus.Connected),
            (channel.CompanyId, channel.WabaId, channel.DisplayNumber, channel.VerifiedName, channel.Coexistence, channel.Status));

        var platformFromConfig = WhatsAppChannel.Connect(null, null, "pn-plat", "waba-p", null, null,
            coexistence: false, hasPayment: true, WhatsAppChannelSource.Configuration, WhatsAppChannel.PlatformUsageTimeZoneId, Now);
        Assert.False(platformFromConfig.ConsultationsEnabled);
        platformFromConfig.Reconnect(null, "waba-p", PhoneNumber.Create("+5491155550003").Value, "Plataforma", coexistence: false, hasPayment: true);
        Assert.Equal((WhatsAppChannelSource.Signup, true), (platformFromConfig.Source, platformFromConfig.ConsultationsEnabled));

        platformFromConfig.SetConsultations(false);
        platformFromConfig.Reconnect(null, "waba-p", PhoneNumber.Create("+5491155550003").Value, "Plataforma", coexistence: false, hasPayment: true);
        Assert.False(platformFromConfig.ConsultationsEnabled);

        channel.Disconnect(Now.AddMinutes(5));
        Assert.Throws<InvalidOperationException>(() =>
            channel.Reconnect(null, "waba-2", PhoneNumber.Create("+5491155550002").Value, "Nuevo", coexistence: false, hasPayment: true));
    }

    [Fact]
    public void Channel_health_restrictions_quality_and_precedence_follow_domain_rules()
    {
        var channel = WhatsAppChannel.Connect(Guid.CreateVersion7(), null, "pn-health", "waba-health",
            PhoneNumber.Create("+5491155550099").Value, "Health", false, true, WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires", Now, WhatsAppQualityRating.Green);
        Assert.Equal((WhatsAppQualityRating.Green, false), (channel.QualityRating, channel.QualityFlagged));

        var future = Now.AddDays(3);
        Assert.True(channel.ApplyRestriction(false, future, Now));
        Assert.Equal(WhatsAppNumberStatus.Restricted, channel.EffectiveStatus(Now.AddHours(1)));
        Assert.Equal(WhatsAppNumberStatus.Connected, channel.EffectiveStatus(future.AddSeconds(1)));

        // Reconexión vencida tiene prioridad sobre restringido y falta de pago; desconectado ignora todo.
        Assert.True(channel.MarkReconnectRequired());
        Assert.Equal(WhatsAppNumberStatus.ReconnectRequired, channel.EffectiveStatus(Now.AddHours(1)));
        Assert.False(channel.ApplyPayment(true, Now));
        Assert.True(channel.ApplyQuality(WhatsAppQualityRating.Red, flagged: true));
        Assert.Equal((WhatsAppQualityRating.Red, true), (channel.QualityRating, channel.QualityFlagged));

        Assert.True(channel.ClearRestriction());
        Assert.Equal(WhatsAppNumberStatus.ReconnectRequired, channel.Status);
        Assert.True(channel.ApplyCheck(false, WhatsAppQualityRating.Yellow, Now.AddHours(2)));
        Assert.Equal((WhatsAppNumberStatus.PaymentMissing, WhatsAppQualityRating.Yellow), (channel.Status, channel.QualityRating));

        Assert.True(channel.ApplyRestriction(true, null, Now.AddHours(3)));
        Assert.Equal(WhatsAppNumberStatus.Restricted, channel.EffectiveStatus(future.AddYears(10)));
        Assert.True(channel.ClearRestriction());
        Assert.Equal(WhatsAppNumberStatus.Connected, channel.Status);
    }

    [Fact]
    public void An_account_event_older_than_the_last_applied_one_changes_nothing()
    {
        var channel = WhatsAppChannel.Connect(Guid.CreateVersion7(), null, "pn-order", "waba-order",
            PhoneNumber.Create("+5491155550098").Value, "Orden", false, true, WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires", Now, WhatsAppQualityRating.Green);

        // La reactivación llega primero y no cambia el estado, pero deja su hora: la restricción anterior, que llega tarde, no aplica.
        Assert.True(channel.ApplyAccountEvent(false, false, null, Now.AddMinutes(2), Now));
        Assert.Equal(WhatsAppNumberStatus.Connected, channel.Status);
        Assert.False(channel.ApplyAccountEvent(true, true, null, Now.AddMinutes(1), Now));
        Assert.Equal((WhatsAppNumberStatus.Connected, false), (channel.Status, channel.IsPermanentlyRestricted));

        // Uno posterior sí aplica, y sin hora no se puede ordenar: se aplica como llega.
        Assert.True(channel.ApplyAccountEvent(true, false, Now.AddDays(1), Now.AddMinutes(3), Now));
        Assert.Equal((WhatsAppNumberStatus.Restricted, Now.AddDays(1)), (channel.Status, channel.RestrictedUntilUtc));
        Assert.True(channel.ApplyAccountEvent(false, false, null, null, Now));
        Assert.Equal((WhatsAppNumberStatus.Connected, Now.AddMinutes(3)), (channel.Status, channel.AccountEventAtUtc));
        Assert.False(channel.ApplyAccountEvent(false, false, null, Now.AddMinutes(3), Now));

        // La excepción que dice la ficha: una restricción sin hora que llega tarde sí pisa la rehabilitación, sin mover la hora.
        Assert.True(channel.ApplyAccountEvent(true, true, null, null, Now));
        Assert.Equal((WhatsAppNumberStatus.Restricted, true, Now.AddMinutes(3)),
            (channel.Status, channel.IsPermanentlyRestricted, channel.AccountEventAtUtc));
    }

    [Fact]
    public void Broadcast_pause_resume_and_cancel_from_paused_preserve_consistency()
    {
        var channelId = Guid.CreateVersion7();
        var broadcast = Broadcast(null);
        Assert.Equal(WhatsAppErrors.BroadcastNotPausedCode, broadcast.Resume().Error.Code);

        broadcast.Start(Now);
        broadcast.Finish(Now.AddMinutes(1));
        broadcast.Pause(channelId, WhatsAppBroadcastPauseReason.ChannelReconnectRequired, Now.AddMinutes(2));
        Assert.Equal((WhatsAppBroadcastStatus.Paused, channelId, WhatsAppBroadcastPauseReason.ChannelReconnectRequired, (DateTime?)null),
            (broadcast.Status, broadcast.PausedChannelId, broadcast.PausedReason, broadcast.SentAtUtc));

        Assert.True(broadcast.Resume().IsSuccess);
        Assert.Equal((WhatsAppBroadcastStatus.Sending, (Guid?)null, (WhatsAppBroadcastPauseReason?)null, (DateTime?)null),
            (broadcast.Status, broadcast.PausedChannelId, broadcast.PausedReason, broadcast.PausedAtUtc));
        Assert.True(broadcast.IsDue(Now.AddMinutes(3)));

        broadcast.Pause(channelId, WhatsAppBroadcastPauseReason.ChannelRestricted, Now.AddMinutes(4));
        Assert.True(broadcast.Cancel().IsSuccess);
        Assert.Equal((WhatsAppBroadcastStatus.Cancelled, (Guid?)null), (broadcast.Status, broadcast.PausedChannelId));
    }

    private static WhatsAppBroadcast Broadcast(DateTime? scheduledAtUtc, string name = "Promo") => WhatsAppBroadcast.Create(name,
        Guid.CreateVersion7(), "Promo", ["20%"], WhatsAppAudienceKind.AllAccepting, null, scheduledAtUtc, 2,
        new Money(0.12m, CurrencyCode.Create("USD").Value));

    [Fact]
    public void A_template_status_older_than_the_last_applied_one_changes_nothing()
    {
        var state = WhatsAppTemplateState.Create("waba-order", "promo", "es_AR", WhatsAppTemplateCategory.Marketing, Now);

        // KAN-676: Meta avisa «aprobada» y después «pendiente», pero el segundo es anterior: llegó tarde y no se aplica.
        Assert.True(state.Apply(null, WhatsAppTemplateStatus.Approved, null, null, Now, Now.AddMinutes(2)));
        Assert.False(state.Apply(null, WhatsAppTemplateStatus.Pending, null, null, Now, Now.AddMinutes(1)));
        Assert.Equal((WhatsAppTemplateStatus.Approved, Now.AddMinutes(2)), (state.Status, state.StatusEventAtUtc));

        // Uno de la misma hora o posterior sí aplica; sin hora (la sincronización) se aplica como llega, sin mover la hora.
        Assert.True(state.Apply(null, WhatsAppTemplateStatus.Paused, null, null, Now, Now.AddMinutes(2)));
        Assert.True(state.Apply(null, WhatsAppTemplateStatus.Approved, null, null, Now));
        Assert.Equal((WhatsAppTemplateStatus.Approved, Now.AddMinutes(2)), (state.Status, state.StatusEventAtUtc));
    }

    [Fact]
    public void A_newer_category_does_not_make_an_older_status_stale()
    {
        var state = WhatsAppTemplateState.Create("waba-order", "promo", "es_AR", WhatsAppTemplateCategory.Marketing, Now);

        // KAN-676: llega primero el cambio de categoría (minuto 2) y después la aprobación, que es del minuto 1: la aprobación
        // vale igual, porque el estado y la categoría llevan cada uno su hora.
        Assert.True(state.Apply(null, null, WhatsAppTemplateCategory.Utility, null, Now, Now.AddMinutes(2)));
        Assert.True(state.Apply(null, WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Marketing, null, Now, Now.AddMinutes(1)));
        Assert.Equal((WhatsAppTemplateStatus.Approved, WhatsAppTemplateCategory.Utility, Now.AddMinutes(1), Now.AddMinutes(2)),
            (state.Status, state.Category, state.StatusEventAtUtc, state.CategoryEventAtUtc));

        // Una categoría más vieja que la aplicada no la pisa, y un borrado más viejo que el estado tampoco aplica.
        Assert.False(state.Apply(null, null, WhatsAppTemplateCategory.Marketing, null, Now, Now.AddMinutes(1)));
        Assert.Equal(WhatsAppTemplateCategory.Utility, state.Category);
        Assert.True(state.IsStatusOlderThanApplied(Now));
        Assert.False(state.IsStatusOlderThanApplied(Now.AddMinutes(1)));
    }

    [Fact]
    public void A_quality_notice_older_than_the_last_applied_one_changes_nothing()
    {
        var channel = WhatsAppChannel.Connect(Guid.CreateVersion7(), null, "pn-quality", "waba-quality",
            PhoneNumber.Create("+5491155550097").Value, "Calidad", false, true, WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires", Now, WhatsAppQualityRating.Green);

        Assert.True(channel.ApplyQuality(WhatsAppQualityRating.Red, true, Now.AddMinutes(2)));
        Assert.False(channel.ApplyQuality(WhatsAppQualityRating.Green, false, Now.AddMinutes(1)));
        Assert.Equal((WhatsAppQualityRating.Red, true, Now.AddMinutes(2), Now.AddMinutes(2)),
            (channel.QualityRating, channel.QualityFlagged, channel.QualityRatingEventAtUtc, channel.QualityFlagEventAtUtc));

        Assert.True(channel.ApplyQuality(WhatsAppQualityRating.Yellow, false, Now.AddMinutes(3)));
        Assert.Equal(WhatsAppQualityRating.Yellow, channel.QualityRating);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_rating_and_the_flag_are_ordered_each_by_its_own_time(bool flagArrivesFirst)
    {
        var channel = WhatsAppChannel.Connect(Guid.CreateVersion7(), null, "pn-quality-split", "waba-quality",
            PhoneNumber.Create("+5491155550096").Value, "Calidad", false, true, WhatsAppChannelSource.Signup,
            "America/Argentina/Buenos_Aires", Now, WhatsAppQualityRating.Yellow);

        // KAN-676: Meta manda la bandera (minuto 1) y la calificación (minuto 2) en avisos separados, en cualquier orden.
        // Un FLAGGED solo y más viejo no se descarta por un GREEN solo y más nuevo, ni al revés.
        var flag = () => channel.ApplyQuality(null, true, Now.AddMinutes(1));
        var rating = () => channel.ApplyQuality(WhatsAppQualityRating.Green, null, Now.AddMinutes(2));
        if (flagArrivesFirst) { Assert.True(flag()); Assert.True(rating()); }
        else { Assert.True(rating()); Assert.True(flag()); }

        Assert.Equal((WhatsAppQualityRating.Green, true, Now.AddMinutes(2), Now.AddMinutes(1)),
            (channel.QualityRating, channel.QualityFlagged, channel.QualityRatingEventAtUtc, channel.QualityFlagEventAtUtc));

        // Cada campo sigue rechazando su propio aviso viejo.
        Assert.False(channel.ApplyQuality(WhatsAppQualityRating.Red, null, Now.AddMinutes(1).AddSeconds(30)));
        Assert.False(channel.ApplyQuality(null, false, Now.AddSeconds(30)));
        Assert.Equal((WhatsAppQualityRating.Green, true), (channel.QualityRating, channel.QualityFlagged));
    }
}
