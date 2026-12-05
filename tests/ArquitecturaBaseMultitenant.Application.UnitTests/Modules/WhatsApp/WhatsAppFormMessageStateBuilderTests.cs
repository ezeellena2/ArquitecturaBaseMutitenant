using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>Qué muestra la tarjeta de un formulario en el chat según su mensaje, su sesión y la hora (E14, §6.8 y B10).</summary>
public sealed class WhatsAppFormMessageStateBuilderTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 4, 15, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(WhatsAppFlowSessionState.Pending, false, 1, WhatsAppMessageFormState.Waiting)]
    [InlineData(WhatsAppFlowSessionState.Pending, false, 0, WhatsAppMessageFormState.Unanswered)]
    [InlineData(WhatsAppFlowSessionState.Pending, false, -1, WhatsAppMessageFormState.Unanswered)]
    [InlineData(WhatsAppFlowSessionState.Pending, true, -1, WhatsAppMessageFormState.Waiting)]
    [InlineData(WhatsAppFlowSessionState.Expired, false, 1, WhatsAppMessageFormState.Unanswered)]
    [InlineData(WhatsAppFlowSessionState.Completed, true, -1, WhatsAppMessageFormState.Answered)]
    public void A_sent_form_is_unanswered_only_when_it_expired_without_a_reply_on_its_way(
        WhatsAppFlowSessionState state, bool replyArrived, int minutesToExpiry, WhatsAppMessageFormState expected)
    {
        var sessionId = Guid.NewGuid();
        var row = Row(WhatsAppMessageDirection.Outbound, sessionId, state) with
        {
            SessionExpiresAtUtc = NowUtc.AddMinutes(minutesToExpiry),
            SessionResponseMessageId = replyArrived ? Guid.NewGuid() : null,
        };

        var card = WhatsAppFormMessageStateBuilder.Build(row, NowUtc);

        Assert.Equal(expected, card.State);
        Assert.Equal(sessionId, card.SessionId);
        Assert.Equal("Visita", card.FormName);
        Assert.Null(card.ErrorCode);
    }

    [Fact]
    public void A_reply_shows_what_happened_to_its_session()
    {
        Assert.Equal(WhatsAppMessageFormState.Unrecognized,
            WhatsAppFormMessageStateBuilder.Build(Row(WhatsAppMessageDirection.Inbound, null, null), NowUtc).State);
        Assert.Equal(WhatsAppMessageFormState.Saving,
            WhatsAppFormMessageStateBuilder.Build(Row(WhatsAppMessageDirection.Inbound, Guid.NewGuid(), WhatsAppFlowSessionState.Pending), NowUtc).State);

        var late = WhatsAppFormMessageStateBuilder.Build(Row(WhatsAppMessageDirection.Inbound, Guid.NewGuid(), WhatsAppFlowSessionState.Expired), NowUtc);
        Assert.Equal(WhatsAppMessageFormState.Late, late.State);
        Assert.Equal(WhatsAppErrors.FlowSessionExpiredCode, late.ErrorCode);

        var rejected = WhatsAppFormMessageStateBuilder.Build(
            Row(WhatsAppMessageDirection.Inbound, Guid.NewGuid(), WhatsAppFlowSessionState.Rejected) with
            {
                SessionErrorCode = "WhatsApp.Flow.NumberAmbiguous",
                SessionErrorFieldLabel = "Cantidad",
            },
            NowUtc);
        Assert.Equal(WhatsAppMessageFormState.Rejected, rejected.State);
        Assert.Equal("WhatsApp.Flow.NumberAmbiguous", rejected.ErrorCode);
        Assert.Equal("Cantidad", rejected.ErrorFieldLabel);

        var saved = WhatsAppFormMessageStateBuilder.Build(
            Row(WhatsAppMessageDirection.Inbound, Guid.NewGuid(), WhatsAppFlowSessionState.Completed) with
            {
                SessionRecordNumber = "VIS-000007",
                OutboundFormTextCleared = true,
            },
            NowUtc);
        Assert.Equal(WhatsAppMessageFormState.Saved, saved.State);
        Assert.Equal("VIS-000007", saved.DisplayNumber);
        Assert.Equal(WhatsAppErrors.MessageUnavailableCode, saved.ErrorCode);
        Assert.False(saved.CanReadValues);
    }

    private static WhatsAppFormMessageRow Row(WhatsAppMessageDirection direction, Guid? sessionId, WhatsAppFlowSessionState? state) =>
        new(Guid.NewGuid(), direction, sessionId, "Visita", 1, state, NowUtc.AddHours(1), null, null, null, null, false);
}
