using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Assistant;

public sealed class AssistantAudioTests
{
    private static readonly DateTime Created = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Only_ready_audio_can_be_attached_and_it_cannot_be_moved_to_another_conversation()
    {
        var audio = Create();
        var conversation = Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(() => audio.Bind(conversation));

        audio.Begin(Created);
        audio.Finish("Revisá lo que anoté.");
        audio.Bind(conversation);
        audio.Bind(conversation);

        Assert.Equal(AssistantAudioState.Ready, audio.State);
        Assert.Equal(conversation, audio.ConversationId);
        Assert.Throws<InvalidOperationException>(() => audio.Bind(Guid.NewGuid()));
    }

    [Fact]
    public void A_transcription_attempt_is_never_started_twice_and_cannot_start_after_its_deadline()
    {
        var audio = Create();
        audio.Begin(Created);
        Assert.Throws<InvalidOperationException>(() => audio.Begin(Created));

        audio.Finish(null);
        audio.Finish("Un proveedor que contestó tarde.");
        Assert.Equal(AssistantAudioState.Failed, audio.State);
        Assert.Null(audio.Transcript);
        Assert.Throws<InvalidOperationException>(() => Create().Begin(Created.AddMinutes(3)));
    }

    private static AssistantAudio Create() => AssistantAudio.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        "test-speech", Created, Created.AddMinutes(2));
}
