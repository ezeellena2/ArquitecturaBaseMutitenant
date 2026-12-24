namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

public interface IAssistantSpeechKeyProtector
{
    byte[] ProtectSpeech(string key);
    string UnprotectSpeech(byte[] ciphertext);
    bool CanUnprotectSpeech(byte[] ciphertext);
}
