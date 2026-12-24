using System.Net;
using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Speech;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

public sealed class OpenAiSpeechClientTests
{
    [Fact]
    public async Task Ogg_is_transcribed_with_the_documented_multipart_and_audio_usage()
    {
        var handler = new FakeOpenAi(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.openai.com/v1/audio/transcriptions", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("test-speech-key", request.Headers.Authorization?.Parameter);
            var parts = Assert.IsType<MultipartFormDataContent>(request.Content).ToArray();
            Assert.Equal("file", parts[0].Headers.ContentDisposition!.Name?.Trim('"'));
            Assert.Contains("audio.ogg", parts[0].Headers.ContentDisposition!.FileName, StringComparison.Ordinal);
            Assert.Equal("audio/ogg", parts[0].Headers.ContentType?.MediaType);
            Assert.Equal("fake-audio", await parts[0].ReadAsStringAsync(ct));
            Assert.Equal("model", parts[1].Headers.ContentDisposition!.Name?.Trim('"'));
            Assert.Equal("gpt-4o-mini-transcribe", await parts[1].ReadAsStringAsync(ct));
            Assert.Equal("response_format", parts[2].Headers.ContentDisposition!.Name?.Trim('"'));
            Assert.Equal("json", await parts[2].ReadAsStringAsync(ct));
            return Response(HttpStatusCode.OK, """
                {"text":" Buenas tardes. ", "usage":{"type":"tokens","input_tokens":12,"output_tokens":5,
                  "input_token_details":{"audio_tokens":12,"text_tokens":0}}}
                """);
        });
        await using var audio = new MemoryStream("fake-audio"u8.ToArray());
        var result = await Client(handler).TranscribeAsync(audio, "audio/ogg; codecs=opus", TestContext.Current.CancellationToken);
        Assert.Equal("Buenas tardes.", result.Text);
        Assert.Equal(12, result.Usage?.InputTokens);
        Assert.Equal(5, result.Usage?.OutputTokens);
        Assert.Null(result.FailureCode);
        Assert.Equal(1, handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.TemporaryRedirect, AssistantErrors.ProviderRejectedCode)]
    [InlineData(HttpStatusCode.Unauthorized, AssistantErrors.ProviderCredentialRejectedCode)]
    [InlineData(HttpStatusCode.TooManyRequests, AssistantErrors.ProviderLimitedCode)]
    [InlineData(HttpStatusCode.ServiceUnavailable, AssistantErrors.ProviderUncertainCode)]
    public async Task Provider_failures_return_only_a_code_in_one_request(HttpStatusCode status, string code)
    {
        var handler = new FakeOpenAi((_, _) =>
        {
            var response = Response(status, "private provider details");
            response.Headers.Location = new Uri("https://redirect.invalid");
            return Task.FromResult(response);
        });
        await using var audio = new MemoryStream("fake-audio"u8.ToArray());
        var result = await Client(handler).TranscribeAsync(audio, "audio/ogg", TestContext.Current.CancellationToken);
        Assert.Equal(code, result.FailureCode);
        Assert.Null(result.Text);
        // La clave rechazada o sin cupo no procesó el audio: consumo cero, la reserva vuelve. Lo demás queda incierto.
        Assert.Equal(status is HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests, result.Usage is { InputTokens: 0, OutputTokens: 0 });
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task An_unreadable_saved_key_fails_without_calling_the_provider_and_consumes_nothing()
    {
        var handler = new FakeOpenAi((_, _) => throw new InvalidOperationException("The provider must not be called."));
        var client = new OpenAiSpeechClient(new ProviderFactory(handler),
            Options.Create(new AssistantSpeechOptions { ApiKey = "test-speech-key" }), new UnreadableKey());
        await using var audio = new MemoryStream("fake-audio"u8.ToArray());

        var result = await client.TranscribeAsync(audio, "audio/ogg", TestContext.Current.CancellationToken);

        Assert.Equal(AssistantErrors.ProviderKeyUnreadableCode, result.FailureCode);
        Assert.Null(result.Text);
        Assert.Equal(new AssistantCallUsage(0, 0, 0, 0, 0, 0, 0, CacheBreakdownComplete: true), result.Usage);
        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public async Task A_key_that_cannot_travel_in_the_header_fails_without_a_request()
    {
        var handler = new FakeOpenAi((_, _) => throw new InvalidOperationException("The provider must not be called."));
        var client = new OpenAiSpeechClient(new ProviderFactory(handler), Options.Create(new AssistantSpeechOptions { ApiKey = "test\nspeech…key" }));
        await using var audio = new MemoryStream("fake-audio"u8.ToArray());

        var result = await client.TranscribeAsync(audio, "audio/ogg", TestContext.Current.CancellationToken);

        Assert.Equal(AssistantErrors.ProviderCredentialRejectedCode, result.FailureCode);
        Assert.Equal(0, result.Usage?.InputTokens);
        Assert.Equal(0, handler.Requests);
    }

    private sealed class UnreadableKey : IAssistantOperationsReader
    {
        public Task<AssistantOperationsResponse> ReadAsync(CancellationToken ct) => Task.FromResult(new AssistantOperationsResponse { HasSpeechKey = true });
        public Task<string?> ReadSpeechKeyAsync(CancellationToken ct) => throw new CryptographicException("isolated");
        public Task<bool> IsSpeechKeyUnreadableAsync(CancellationToken ct) => Task.FromResult(true);
        public void Invalidate() { }
    }

    private static OpenAiSpeechClient Client(FakeOpenAi handler) =>
        new(new ProviderFactory(handler), Options.Create(new AssistantSpeechOptions { ApiKey = "test-speech-key" }));

    private static HttpResponseMessage Response(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class ProviderFactory(FakeOpenAi handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.Equal(OpenAiSpeechClient.TransportName, name);
            return new HttpClient(handler);
        }
    }

    private sealed class FakeOpenAi(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        internal int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return send(request, cancellationToken);
        }
    }
}
