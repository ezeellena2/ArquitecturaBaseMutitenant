using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppChatTranscriptTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Audio_persists_one_transcript_and_purges_it_with_the_message()
    {
        var audio = WhatsAppChatMessage.Inbound(Guid.NewGuid(), "wamid.audio", null, WhatsAppMediaKind.Audio, NowUtc);
        Assert.True(audio.RecordTranscription(" Buenas tardes. "));
        Assert.False(audio.RecordTranscription("Otra respuesta."));
        Assert.False(audio.RecordTranscription(null));
        Assert.Equal("Buenas tardes.", audio.Transcript);
        Assert.Null(audio.TranscriptionFailed);

        audio.ClearContent();
        Assert.Null(audio.Transcript);
        Assert.Null(audio.TranscriptionFailed);
        Assert.Equal(WhatsAppMediaKind.Audio, audio.MediaKind);
    }

    [Fact]
    public void A_failure_is_terminal_and_cannot_be_attached_to_another_type_of_message()
    {
        var chat = Guid.NewGuid();
        var audio = WhatsAppChatMessage.Inbound(chat, "wamid.audio", null, WhatsAppMediaKind.Audio, NowUtc);
        var document = WhatsAppChatMessage.Inbound(chat, "wamid.document", null, WhatsAppMediaKind.Document, NowUtc);
        Assert.True(audio.RecordTranscription(" "));
        Assert.True(audio.TranscriptionFailed);
        Assert.False(audio.RecordTranscription("Hola."));
        Assert.False(document.RecordTranscription("Hola."));
    }
}
