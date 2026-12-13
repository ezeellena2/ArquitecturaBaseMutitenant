using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public static class AssistantAudioErrors
{
    public static readonly Error NotFound = Error.NotFound("Assistant.Audio.NotFound", "We couldn't find that audio.");
    public static readonly Error Unreadable = Error.Validation("Assistant.Audio.Unreadable", "We couldn't use that audio. Record it again.");
    public static readonly Error NotReady = Error.Conflict("Assistant.Audio.NotReady", "The audio is still being transcribed.");
    public static readonly Error RequestConflict = Error.Conflict("Assistant.Audio.RequestConflict", "That audio request was already used for a different recording.");
}
