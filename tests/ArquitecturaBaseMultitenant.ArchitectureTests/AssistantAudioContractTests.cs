using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class AssistantAudioContractTests
{
    [Fact]
    public void Audio_is_private_to_the_organization_and_uses_a_durable_multipart_upload()
    {
        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json")));
        var paths = contract.RootElement.GetProperty("paths");
        const string audio = "/api/organization/assistant/audio";
        Assert.Equal(3, paths.EnumerateObject().Count(path => path.Name.Contains("/assistant/audio", StringComparison.Ordinal)));

        var upload = paths.GetProperty(audio).GetProperty("post");
        Assert.Equal("business", upload.GetProperty("x-access").GetString());
        Assert.Equal("feature:assistant", upload.GetProperty("x-module-gate").GetString());
        Assert.Equal(Permissions.Assistant.Use, Assert.Single(upload.GetProperty("x-permissions").EnumerateArray()).GetString());
        Assert.Equal("DurableReference", upload.GetProperty("x-idempotency-mode").GetString());
        var fields = upload.GetProperty("requestBody").GetProperty("content").GetProperty("multipart/form-data").GetProperty("schema");
        Assert.Equal(new[] { "file", "requestId" }, fields.GetProperty("required").EnumerateArray().Select(field => field.GetString()).Order(StringComparer.Ordinal));
        Assert.True(upload.GetProperty("responses").TryGetProperty("202", out _));
        Assert.True(upload.GetProperty("responses").TryGetProperty("429", out _));

        var playback = paths.GetProperty(audio + "/{requestId}/file").GetProperty("get").GetProperty("responses").GetProperty("200");
        var types = playback.GetProperty("content").EnumerateObject().Select(type => type.Name).Order(StringComparer.Ordinal);
        Assert.Equal(new[] { "audio/mp4", "audio/webm" }, types);
        var headers = playback.GetProperty("headers");
        Assert.Equal("no-store", Assert.Single(headers.GetProperty("Cache-Control").GetProperty("schema").GetProperty("enum").EnumerateArray()).GetString());
        Assert.Equal("nosniff", Assert.Single(headers.GetProperty("X-Content-Type-Options").GetProperty("schema").GetProperty("enum").EnumerateArray()).GetString());
    }
}
