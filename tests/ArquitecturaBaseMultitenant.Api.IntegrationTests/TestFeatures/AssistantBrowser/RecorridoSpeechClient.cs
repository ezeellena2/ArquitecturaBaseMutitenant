using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;

/// <summary>Transcripción sintética del Opus fijo de la fixture, jamás llama al proveedor externo.</summary>
internal sealed class RecorridoSpeechClient : IAssistantSpeechClient
{
    public RecorridoSpeechClient(IHostEnvironment environment)
    {
        if (!environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("The speech fixture requires Testing.");
    }

    public bool CanTranscribe(string mediaType) => mediaType == FileMediaTypes.AudioOgg;

    public async Task<AssistantChannelProviderResponse> TranscribeAsync(Stream audio, string mediaType, CancellationToken cancellationToken)
    {
        var header = new byte[4];
        await audio.ReadExactlyAsync(header, cancellationToken);
        if (!CanTranscribe(mediaType) || !header.AsSpan().SequenceEqual("OggS"u8))
            throw new InvalidOperationException("A synthetic Opus audio file is required.");
        return new("¿Hacen envíos a Córdoba?", new AssistantCallUsage(10, 2, 0, 0, 0, 0, 0, true), null);
    }
}
