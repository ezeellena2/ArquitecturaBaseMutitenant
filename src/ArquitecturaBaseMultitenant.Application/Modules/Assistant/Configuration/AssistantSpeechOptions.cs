namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;

public sealed class AssistantSpeechOptions
{
    public const string SectionName = "Speech:OpenAI";
    public const string DefaultModel = "gpt-4o-mini-transcribe";
    public string Model { get; init; } = DefaultModel;
    public string? ApiKey { get; init; }
}
