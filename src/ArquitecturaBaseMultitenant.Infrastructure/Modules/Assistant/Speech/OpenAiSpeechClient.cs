using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Speech;

internal sealed class OpenAiSpeechClient(IHttpClientFactory clients, IOptions<AssistantSpeechOptions> options, IAssistantOperationsReader? operations = null) : IAssistantSpeechClient
{
    internal const string TransportName = "openai-speech";
    private const long MaximumResponseBytes = 1024 * 1024;
    private static readonly Uri TranscriptionsUri = new("https://api.openai.com/v1/audio/transcriptions");

    public bool CanTranscribe(string mediaType) =>
        MediaTypeHeaderValue.TryParse(mediaType, out var contentType) && Extension(contentType.MediaType) is not null;

    public async Task<AssistantChannelProviderResponse> TranscribeAsync(Stream audio, string mediaType, CancellationToken cancellationToken)
    {
        var operational = operations is null ? null : await operations.ReadAsync(cancellationToken);
        string? key;
        try { key = operations is null ? options.Value.ApiKey : await operations.ReadSpeechKeyAsync(cancellationToken); }
        // 0064 §7: la clave que dejó de abrirse falla sin llamar al proveedor. El intento se cierra y la reserva vuelve.
        catch (CryptographicException) { return NotSent(AssistantErrors.ProviderKeyUnreadableCode); }
        if (string.IsNullOrWhiteSpace(key))
            return NotSent(AssistantErrors.ProviderUnavailableCode);
        if (!AssistantOperationPolicy.IsSpeechKey(key)) return NotSent(AssistantErrors.ProviderCredentialRejectedCode);
        if (!MediaTypeHeaderValue.TryParse(mediaType, out var contentType) || Extension(contentType.MediaType) is not { } extension)
            return NotSent(AssistantErrors.ProviderModelRejectedCode);

        using var body = new MultipartFormDataContent();
        var file = new StreamContent(audio);
        file.Headers.ContentType = contentType;
        body.Add(file, "file", "audio." + extension);
        body.Add(new StringContent(operational?.SpeechModel ?? options.Value.Model), "model");
        body.Add(new StringContent("json"), "response_format");
        using var request = new HttpRequestMessage(HttpMethod.Post, TranscriptionsUri) { Content = body };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var client = clients.CreateClient(TransportName);

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var refused = AssistantProviderFailureClassifier.FromStatus(response.StatusCode);
                // Con la clave rechazada o sin cupo el proveedor no procesó el audio: no hay consumo que cobrarle a la organización.
                return refused is AssistantErrors.ProviderCredentialRejectedCode or AssistantErrors.ProviderLimitedCode ? NotSent(refused) : Failure(refused);
            }
            await response.Content.LoadIntoBufferAsync(MaximumResponseBytes, cancellationToken);
            var transcription = await response.Content.ReadFromJsonAsync<OpenAiTranscription>(cancellationToken);
            var usage = transcription?.Usage;
            if (usage is not { Type: "tokens", InputTokens: >= 0, OutputTokens: >= 0 })
                return Failure(AssistantErrors.ProviderUncertainCode);
            // El audio original va sin prompt ni pistas de idioma, por lo que no se facturan tokens de texto de entrada.
            // Si OpenAI desglosa su entrada, se cobra la parte de audio, cuya tarifa está sembrada para este modelo.
            var input = usage.InputTokenDetails?.AudioTokens ?? usage.InputTokens;
            if (input < 0 || input > usage.InputTokens || usage.InputTokenDetails?.TextTokens is > 0)
                return Failure(AssistantErrors.ProviderUncertainCode);
            var counts = new AssistantCallUsage(input, usage.OutputTokens, 0, 0, 0, 0, 0, CacheBreakdownComplete: true);
            return new(transcription?.Text?.Trim(), counts, FailureCode: null);
        }
        catch (HttpRequestException failure)
        {
            var code = AssistantProviderFailureClassifier.Classify(failure);
            // El fallo al resolver o conectar prueba que el audio no salió; se cierra la reserva sin consumo.
            return code == AssistantErrors.ProviderUnavailableCode ? NotSent(code) : Failure(code);
        }
        catch (JsonException)
        {
            return Failure(AssistantErrors.ProviderUncertainCode);
        }
        catch (IOException)
        {
            return Failure(AssistantErrors.ProviderUncertainCode);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failure(AssistantErrors.ProviderUncertainCode);
        }
    }

    private static AssistantChannelProviderResponse Failure(string code) => new(null, null, code);

    /// <summary>El audio no salió o el proveedor lo rechazó sin procesarlo: consumo cero, así el cierre devuelve la reserva entera.</summary>
    private static AssistantChannelProviderResponse NotSent(string code) =>
        new(null, new AssistantCallUsage(0, 0, 0, 0, 0, 0, 0, CacheBreakdownComplete: true), code);

    private static string? Extension(string? mediaType) => mediaType?.ToLowerInvariant() switch
    {
        FileMediaTypes.AudioOgg => "ogg",
        FileMediaTypes.AudioMpeg => "mp3",
        FileMediaTypes.AudioMp4 => "m4a",
        "audio/wav" => "wav",
        FileMediaTypes.AudioWebm => "webm",
        _ => null,
    };

    private sealed record OpenAiTranscription(string? Text, OpenAiTranscriptionUsage? Usage);

    private sealed record OpenAiTranscriptionUsage(
        string? Type,
        [property: JsonPropertyName("input_tokens")] long? InputTokens,
        [property: JsonPropertyName("output_tokens")] long? OutputTokens,
        [property: JsonPropertyName("input_token_details")] OpenAiTranscriptionInput? InputTokenDetails);

    private sealed record OpenAiTranscriptionInput(
        [property: JsonPropertyName("audio_tokens")] long? AudioTokens,
        [property: JsonPropertyName("text_tokens")] long? TextTokens);
}
