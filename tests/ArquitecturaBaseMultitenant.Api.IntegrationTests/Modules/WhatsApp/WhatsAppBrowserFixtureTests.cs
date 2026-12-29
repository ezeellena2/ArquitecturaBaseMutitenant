using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>El canal privado de control sólo acepta órdenes acotadas a escenarios y destinos sintéticos.</summary>
public sealed class WhatsAppBrowserFixtureTests
{
    [Fact]
    public void Menu_accepts_only_matching_button_and_row_formats()
    {
        var action = Guid.NewGuid();
        var button = $"assistant:{action:N}:0";
        var row = $"document:{action:N}:2";
        Assert.True(new WhatsAppBrowserReply("button", button).IsValid());
        Assert.True(new WhatsAppBrowserReply("list", row).IsValid());
        Assert.False(new WhatsAppBrowserReply("button", row).IsValid());
        Assert.False(new WhatsAppBrowserReply("list", button).IsValid());
        Assert.False(new WhatsAppBrowserReply("button", $"assistant:{Guid.Empty:N}:0").IsValid());
        Assert.False(new WhatsAppBrowserReply("list", row + "0").IsValid());
    }

    [Theory]
    [InlineData("code", "signup-1440", "+5491134567880", true)]
    [InlineData("begin", "operator", "+5491134567899", true)]
    [InlineData("events", "recovery-390", "+5491134567881", true)]
    [InlineData("operatorCode", "platform", "+5491134567899", true)]
    [InlineData("sql", "signup", "+5491134567880", false)]
    [InlineData("code", "", "+5491134567880", false)]
    [InlineData("code", "../other", "+5491134567880", false)]
    [InlineData("code", "signup", "+5491199999999", false)]
    [InlineData("code", "signup", "+54911345678800", false)]
    [InlineData("code", "signup", "+549113456788x", false)]
    public void Control_rejects_unknown_operations_and_non_fixture_destinations(string kind, string scenario, string phone, bool expected) =>
        Assert.Equal(expected, new WhatsAppBrowserRequest(kind, scenario, phone).IsValid());

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void Control_is_unavailable_outside_testing(string environment)
    {
        using var services = Services(environment);
        Assert.Throws<InvalidOperationException>(() => new WhatsAppBrowserControl(services));
    }

    [Fact]
    public async Task A_scenario_cannot_read_another_destination_or_replace_its_cursor()
    {
        using var services = Services("Testing");
        using var client = new HttpClient();
        var control = new WhatsAppBrowserControl(services);
        var request = new WhatsAppBrowserRequest("begin", "signup", "+5491134567880");
        await control.ExecuteAsync(request, client, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidOperationException>(() => control.ExecuteAsync(request, client, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<InvalidOperationException>(() => control.ExecuteAsync(request with { Kind = "code", Phone = "+5491134567881" }, client, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<InvalidOperationException>(() => control.ExecuteAsync(request with { Kind = "code", Scenario = "other" }, client, TestContext.Current.CancellationToken));
    }

    private static ServiceProvider Services(string environment) => new ServiceCollection()
        .AddSingleton<IHostEnvironment>(new FixtureEnvironment { EnvironmentName = environment })
        .AddSingleton(TimeProvider.System).BuildServiceProvider();

    [Theory]
    [InlineData("1440")]
    [InlineData("390")]
    public void Private_commands_require_exact_identifiers_and_backup_email_scenario(string width)
    {
        var recovery = JsonSerializer.Deserialize<WhatsAppBrowserRequest>(
            "{\"Kind\":\"recoveryNotice\",\"Scenario\":\"recovered-1440\",\"Phone\":\"+5491134567880\",\"RecoveryId\":\"9e9ed364-3d8f-48c7-a126-f07bbbc31537\"}")!;
        Assert.True(recovery.IsValid());
        var email = JsonSerializer.Deserialize<WhatsAppBrowserRequest>(
            "{\"Kind\":\"methodEmailCode\",\"Scenario\":\"backup-email-" + width + "\",\"Phone\":\"+5491134567880\",\"Email\":\"e8-backup-" + width + "@example.test\",\"MethodId\":\"9e9ed364-3d8f-48c7-a126-f07bbbc31537\"}")!;
        Assert.True(email.IsValid());
        Assert.Equal(nameof(WhatsAppBrowserRequest), email.ToString());
    }

    [Fact]
    public void Private_commands_reject_missing_empty_or_non_matching_identifiers()
    {
        var id = Guid.NewGuid();
        var recovery = new WhatsAppBrowserRequest("recoveryNotice", "recovered-1440", "+5491134567880", RecoveryId: id);
        Assert.False((recovery with { RecoveryId = null }).IsValid());
        Assert.False((recovery with { RecoveryId = Guid.Empty }).IsValid());
        var email = new WhatsAppBrowserRequest("methodEmailCode", "backup-email-1440", recovery.Phone,
            Email: "e8-backup-1440@example.test", MethodId: id);
        Assert.True(email.IsValid());
        Assert.False((email with { MethodId = null }).IsValid());
        Assert.False((email with { MethodId = Guid.Empty }).IsValid());
        Assert.False((email with { Email = "e8-backup-1440@example.com" }).IsValid());
        Assert.False((email with { Email = "e8-backup-390@example.test" }).IsValid());
        Assert.False((email with { Scenario = "backup-email-800" }).IsValid());
        Assert.False((email with { Scenario = "other" }).IsValid());
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WhatsAppBrowserRequest>(
            "{\"Kind\":\"recoveryNotice\",\"RecoveryId\":\"invalid\"}"));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void Simulated_flow_client_and_sender_are_unavailable_outside_testing(string environment)
    {
        var hostEnv = new FixtureEnvironment { EnvironmentName = environment };
        Assert.Throws<InvalidOperationException>(() => new FakeWhatsAppFlowClient(hostEnv, TimeProvider.System));
        Assert.Throws<InvalidOperationException>(() => new FlowTokenRecordingSender(hostEnv, TimeProvider.System));
        Assert.Throws<InvalidOperationException>(() => new RecorridoWhatsAppMediaClient(hostEnv));
    }

    [Fact]
    public void Flow_simulation_commands_validate_field_keys_answer_shapes_and_indices()
    {
        var deliver = new WhatsAppBrowserRequest("orgDeliver", "e14-sim", "+5491134567860");
        Assert.True(deliver.IsValid());
        Assert.False((deliver with { Answers = new Dictionary<string, JsonElement>() }).IsValid());
        Assert.False((deliver with { FlowIndex = 0 }).IsValid());

        var fieldId = Guid.CreateVersion7();
        using var doc = JsonDocument.Parse($$"""
            {
              "Kind": "orgFormReply",
              "Scenario": "e14-sim",
              "Phone": "+5491134567860",
              "Answers": {
                "{{fieldId:D}}": "Metalúrgica Sur",
                "field_0195b3a0111170008000000000000001": ["o1", "o2"],
                "field_0195b3a0111170008000000000000002": null
              },
              "FlowIndex": 0
            }
            """);
        var reply = JsonSerializer.Deserialize<WhatsAppBrowserRequest>(doc.RootElement.GetRawText())!;
        Assert.True(reply.IsValid());
        Assert.False((reply with { Answers = null }).IsValid());
        Assert.False((reply with { FlowIndex = -1 }).IsValid());
        Assert.False((reply with { FlowIndex = 101 }).IsValid());
        Assert.False((reply with { Kind = "orgProcess" }).IsValid());

        using var hostileToken = JsonDocument.Parse("""{"flow_token":"injected"}""");
        var withTokenKey = reply with
        {
            Answers = hostileToken.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone()),
        };
        Assert.False(withTokenKey.IsValid());

        using var hostileControl = JsonDocument.Parse("{\"field_0195b3a0111170008000000000000001\":\"bad\\u0000val\"}");
        var withNul = reply with
        {
            Answers = hostileControl.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone()),
        };
        Assert.False(withNul.IsValid());
    }

    [Theory]
    [InlineData("orgInboundPhoto")]
    [InlineData("orgLostFormReply")]
    public async Task Media_commands_are_only_available_to_their_private_scenario(string kind)
    {
        using var services = Services("Testing");
        using var client = new HttpClient();
        var control = new WhatsAppBrowserControl(services);
        var request = new WhatsAppBrowserRequest(kind, "e18-media", "+5491134567862");
        Assert.True(request.IsValid());
        Assert.False((request with { Phone = "+5491199999999" }).IsValid());
        await Assert.ThrowsAsync<InvalidOperationException>(() => control.ExecuteAsync(request, client, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("photo", true)]
    [InlineData("photoAlt", true)]
    [InlineData("document", true)]
    [InlineData("badPhotoHash", true)]
    [InlineData("unavailablePhoto", true)]
    [InlineData("https://example.test/photo.png", false)]
    [InlineData("../photo.png", false)]
    public void Flow_media_command_accepts_only_named_synthetic_files(string descriptor, bool expected)
    {
        using var payload = JsonDocument.Parse($$"""
            {
                "kind": "orgFormReply", "scenario": "e18-media", "phone": "+5491134567862",
                "answers": {},
                "files": { "0195b3a0-1117-1000-8000-000000000001": [{{JsonSerializer.Serialize(descriptor)}}] }
            }
            """);
        var command = payload.RootElement.Deserialize<WhatsAppBrowserRequest>(JsonSerializerOptions.Web)!;
        Assert.Equal(expected, command.IsValid());
    }

    [Fact]
    public void Flow_media_command_keeps_optional_fields_absent_and_disallows_duplicate_answers()
    {
        var fieldId = Guid.CreateVersion7();
        var file = new Dictionary<Guid, IReadOnlyList<string>> { [fieldId] = ["photo", "photoAlt"] };
        var reply = new WhatsAppBrowserRequest("orgFormReply", "e18-media", "+5491134567862",
            Answers: new Dictionary<string, JsonElement>(), Files: file);
        Assert.True(reply.IsValid());
        Assert.True((reply with { Files = null }).IsValid());
        Assert.False((reply with { Kind = "orgProcess", Answers = null }).IsValid());
        Assert.False((reply with
        {
            Answers = new Dictionary<string, JsonElement>
            {
                ["field_" + fieldId.ToString("N").ToUpperInvariant()] = JsonSerializer.SerializeToElement("duplicado"),
            },
        }).IsValid());
        Assert.False((reply with
        {
            Files = new Dictionary<Guid, IReadOnlyList<string>> { [fieldId] = new string[11] },
        }).IsValid());
        Assert.False((reply with { Files = new Dictionary<Guid, IReadOnlyList<string>> { [fieldId] = [] } }).IsValid());
    }

    [Theory]
    [InlineData("_r0", true)]
    [InlineData("_r1", true)]
    [InlineData("_r10", true)]
    [InlineData("_r01", false)]
    [InlineData("_r11", false)]
    [InlineData("_r", false)]
    public void Flow_reply_accepts_and_preserves_the_position_of_repeated_fields(string suffix, bool valid)
    {
        var field = Guid.CreateVersion7();
        var request = new WhatsAppBrowserRequest("orgFormReply", "e19-rows", "+5491134567862", Answers:
            new Dictionary<string, JsonElement> { ["field_" + field.ToString("N").ToUpperInvariant() + suffix] = JsonSerializer.SerializeToElement("1") });

        Assert.Equal(valid, request.IsValid());
        if (valid) Assert.Equal("field_" + field.ToString("N") + suffix, WhatsAppBrowserRequest.NormalizeAnswerKey(Assert.Single(request.Answers!).Key));
    }

    [Fact]
    public void Flow_reply_accepts_more_answers_than_a_form_has_questions_and_keeps_omissions()
    {
        var rowFields = Enumerable.Range(1, 50).Select(_ => "field_" + Guid.CreateVersion7().ToString("N") + "_r1")
            .ToDictionary(key => key, _ => JsonSerializer.SerializeToElement("1"));
        var request = new WhatsAppBrowserRequest("orgFormReply", "e19-rows", "+5491134567862", Answers: rowFields);

        Assert.True(request.IsValid());
        Assert.Equal(50, request.Answers!.Count);
    }

    [Theory]
    [InlineData("photo", FileMediaTypes.Png, true)]
    [InlineData("photoAlt", FileMediaTypes.Png, true)]
    [InlineData("document", FileMediaTypes.Pdf, true)]
    [InlineData("badPhotoHash", FileMediaTypes.Png, false)]
    public async Task Simulated_media_delivers_scoped_bytes_and_metadata_and_closes_its_stream(string fixture, string mimeType, bool matchesHash)
    {
        var client = new RecorridoWhatsAppMediaClient(new FixtureEnvironment());
        const string phoneNumberId = WhatsAppBrowserControl.OrganizationNumberPrefix + "e18-media";
        var staged = client.Stage(phoneNumberId, fixture);
        var ct = TestContext.Current.CancellationToken;

        var wrongNumber = await client.DownloadAsync<int>(staged.Id, phoneNumberId + "-foreign",
            WhatsAppBrowserControl.OrganizationToken, (_, _) => throw new InvalidOperationException(), ct);
        var wrongToken = await client.DownloadAsync<int>(staged.Id, phoneNumberId,
            RecorridoWhatsAppModule.PlatformToken, (_, _) => throw new InvalidOperationException(), ct);
        Assert.Equal(WhatsAppMediaOutcome.Rejected, wrongNumber.Outcome);
        Assert.Equal(WhatsAppMediaOutcome.Rejected, wrongToken.Outcome);

        Stream? received = null;
        var result = await client.DownloadAsync(staged.Id, phoneNumberId, WhatsAppBrowserControl.OrganizationToken, async (body, token) =>
        {
            received = body.Content;
            Assert.Equal(staged.Id, body.Id);
            Assert.Equal(mimeType, body.MediaType);
            Assert.Equal(staged.Sha256, body.Sha256);
            using var buffer = new MemoryStream();
            await body.Content.CopyToAsync(buffer, token);
            var bytes = buffer.ToArray();
            Assert.Equal(body.ByteLength, bytes.LongLength);
            Assert.True(FileSignaturePolicy.Matches(mimeType, bytes));
            Assert.Equal(matchesHash, body.Sha256 == Convert.ToHexStringLower(SHA256.HashData(bytes)));
            return bytes.Length;
        }, ct);
        Assert.Equal(WhatsAppMediaOutcome.Success, result.Outcome);
        Assert.True(result.Value > 0);
        Assert.NotNull(received);
        Assert.False(received.CanRead);
    }

    [Fact]
    public async Task Simulated_media_can_keep_a_download_unavailable_and_disposes_accepted_uploads()
    {
        var client = new RecorridoWhatsAppMediaClient(new FixtureEnvironment());
        const string number = WhatsAppBrowserControl.OrganizationNumberPrefix + "e18-media";
        var ct = TestContext.Current.CancellationToken;
        var staged = client.Stage(number, "unavailablePhoto");
        var unavailable = await client.DownloadAsync<int>(staged.Id, number, WhatsAppBrowserControl.OrganizationToken,
            (_, _) => throw new InvalidOperationException(), ct);
        Assert.Equal(WhatsAppMediaOutcome.Unavailable, unavailable.Outcome);

        var upload = new MemoryStream("medio simulado"u8.ToArray());
        var sent = await client.UploadAsync(number, WhatsAppBrowserControl.OrganizationToken, upload,
            FileMediaTypes.Pdf, "fixture.pdf", ct);
        Assert.Equal(WhatsAppMediaOutcome.Success, sent.Outcome);
        Assert.NotNull(sent.MediaId);
        Assert.All(sent.MediaId, character => Assert.True(char.IsAsciiDigit(character)));
        Assert.False(upload.CanRead);
    }

    private sealed class FixtureEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Fixture";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
