using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppFlowFilesTests
{
    private const string PreviousProfile = "flow-static-7.3-r9";
    private const string FileProfile = "flow-static-7.3-r10";
    private const int KiB = 1024;

    [Fact]
    public void Picker_screens_keep_question_order_and_use_the_first_screen_data_and_sealed_size()
    {
        var shortText = Question(StructuredQuestionType.ShortText, "Referencia");
        var photo = Question(StructuredQuestionType.Photo, new string('f', 80)) with
        {
            MaxFiles = 2,
            MinFiles = 0,
            Help = new string('h', 300),
            PhotoSource = StructuredPhotoSource.CameraOnly,
        };
        var catalog = Question(StructuredQuestionType.Choice, "Visita") with { CatalogId = Guid.NewGuid() };
        var document = Question(StructuredQuestionType.Document, "Comprobante") with { MaxFiles = 1, MinFiles = 1, Required = true };
        var version = Version(shortText, photo, catalog, document) with { MaxFileBytes = 7 * KiB * KiB };

        Assert.True(WhatsAppFlowBuilder.Check(version).IsValid);
        var built = WhatsAppFlowBuilder.Build(version);
        using var json = JsonDocument.Parse(built.FlowJson);
        var screens = json.RootElement.GetProperty("screens").EnumerateArray().ToArray();
        Assert.Equal(FileProfile, built.Profile);
        Assert.Collection(screens,
            screen => Assert.Equal("FORM", ScreenId(screen)),
            screen => Assert.Equal("FORM_A", ScreenId(screen)),
            screen => Assert.Equal("FORM_B", ScreenId(screen)));

        var photoControl = Children(screens[1])[0];
        Assert.Equal("PhotoPicker", photoControl.GetProperty("type").GetString());
        Assert.Equal(2, photoControl.GetProperty("max-uploaded-photos").GetInt32());
        Assert.Equal(0, photoControl.GetProperty("min-uploaded-photos").GetInt32());
        Assert.Equal(7 * KiB, photoControl.GetProperty("max-file-size-kb").GetInt32());
        Assert.Equal("camera", photoControl.GetProperty("photo-source").GetString());
        Assert.Equal(photo.Help, photoControl.GetProperty("description").GetString());
        Assert.False(photoControl.TryGetProperty("required", out _));

        var catalogKey = WhatsAppFlowBuilder.FieldKey(catalog.FieldId);
        Assert.Equal($"${{screen.FORM.data.{catalogKey}}}", Children(screens[1])[1].GetProperty("data-source").GetString());
        Assert.True(screens[0].GetProperty("data").TryGetProperty(catalogKey, out _));
        Assert.False(screens[1].TryGetProperty("data", out _));
        Assert.Empty(Footer(screens[1]).GetProperty("payload").EnumerateObject());
        Assert.Equal("FORM_B", Footer(screens[1]).GetProperty("next").GetProperty("name").GetString());

        var documentControl = Children(screens[2])[0];
        Assert.Equal("DocumentPicker", documentControl.GetProperty("type").GetString());
        Assert.Equal(7 * KiB, documentControl.GetProperty("max-file-size-kb").GetInt32());
        Assert.Equal(1, documentControl.GetProperty("min-uploaded-documents").GetInt32());
        Assert.Equal(7, documentControl.GetProperty("allowed-mime-types").GetArrayLength());
        Assert.Equal("complete", Footer(screens[2]).GetProperty("name").GetString());
        var photoKey = WhatsAppFlowBuilder.FieldKey(photo.FieldId);
        Assert.Equal($"${{screen.FORM_A.form.{photoKey}}}", Footer(screens[2]).GetProperty("payload").GetProperty(photoKey).GetString());

        Assert.Equal("${screen.FORM.data.sys_continue}", Children(screens[1])[2].GetProperty("label").GetString());
        Assert.Equal("Continue", WhatsAppFlowBuilder.BuildRuntimeData(version, "en-US")!["sys_continue"]!.GetValue<string>());
        var invalidControl = Assert.Single(WhatsAppFlowBuilder.MapValidationPointers(built.ChildTargets, ["screens[1].layout.children[0].children[0]"]));
        Assert.Equal(photo.FieldId, invalidControl.FieldId);
    }

    [Fact]
    public void Response_budget_is_64_KiB_only_for_maps_with_a_picker_and_old_r9_still_reads_16_KiB()
    {
        var photo = Question(StructuredQuestionType.Photo, "Foto") with { MinFiles = 0, MaxFiles = 2, PhotoSource = StructuredPhotoSource.CameraOrGallery };
        var version = Version(photo) with { MaxFileBytes = 5 * KiB * KiB };
        var withFiles = WhatsAppFlowBuilder.Build(version);
        var withoutFiles = WhatsAppFlowBuilder.Build(Version(Question(StructuredQuestionType.ShortText, "Detalle")));
        var legacyMap = withoutFiles.FieldMapJson.Replace(withoutFiles.Profile, PreviousProfile, StringComparison.Ordinal);

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified,
            WhatsAppFlowReplyVerifier.Verify(AtSize("{}", 64 * KiB), withFiles.Profile, withFiles.FieldMapJson, "es", null).Outcome);
        Assert.Equal(WhatsAppErrors.FlowResponseTooLargeCode,
            WhatsAppFlowReplyVerifier.Verify(AtSize("{}", 64 * KiB + 1), withFiles.Profile, withFiles.FieldMapJson, "es", null).ErrorCode);
        Assert.Equal(WhatsAppErrors.FlowResponseTooLargeCode,
            WhatsAppFlowReplyVerifier.Verify(AtSize("{}", 16 * KiB + 1), withoutFiles.Profile, withoutFiles.FieldMapJson, "es", null).ErrorCode);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified,
            WhatsAppFlowReplyVerifier.Verify(AtSize("{}", 16 * KiB), PreviousProfile, legacyMap, "es", null).Outcome);
        Assert.Equal(WhatsAppErrors.FlowResponseTooLargeCode,
            WhatsAppFlowReplyVerifier.Verify(AtSize("{}", 16 * KiB + 1), PreviousProfile, legacyMap, "es", null).ErrorCode);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.UnknownProfile,
            WhatsAppFlowReplyVerifier.Verify("{}", PreviousProfile, withFiles.FieldMapJson, "es", null).Outcome);
    }

    [Fact]
    public void Response_preserves_an_integer_id_larger_than_the_JavaScript_safe_range()
    {
        var photo = Question(StructuredQuestionType.Photo, "Foto") with { MinFiles = 0, MaxFiles = 2, PhotoSource = StructuredPhotoSource.CameraOrGallery };
        var built = WhatsAppFlowBuilder.Build(Version(photo) with { MaxFileBytes = 5 * KiB * KiB });
        var key = WhatsAppFlowBuilder.FieldKey(photo.FieldId);
        var raw = $$"""
            { "{{key}}": [{ "id": 9007199254740993, "file_name": "foto.jpg", "mime_type": "image/jpeg", "sha256": "PqHgadp8cJ/N6mvAYGNMxhs9Ra5hbZFcctCtCClXsMU=" }] }
            """;

        var verified = WhatsAppFlowReplyVerifier.Verify(raw, built.Profile, built.FieldMapJson, "es", null);

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, verified.Outcome);
        var file = Assert.Single(verified.Files!);
        Assert.Equal(photo.FieldId, file.FieldId);
        Assert.Equal(0, file.Position);
        Assert.Equal("9007199254740993", file.MediaId);
        Assert.Equal(Convert.ToHexStringLower(Convert.FromBase64String("PqHgadp8cJ/N6mvAYGNMxhs9Ra5hbZFcctCtCClXsMU=")), file.Sha256);
        Assert.Equal(5 * KiB * KiB, verified.MaxFileBytes);
        Assert.Empty(verified.Values!);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[\"123\"]")]
    [InlineData("[{\"id\":123,\"file_name\":\"foto.jpg\",\"mime_type\":\"image/jpeg\",\"sha256\":\"malo\"}]")]
    [InlineData("[{\"id\":1e3,\"file_name\":\"foto.jpg\",\"mime_type\":\"image/jpeg\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"}]")]
    public void Invalid_picker_answers_reject_the_entire_response_and_name_the_question(string media)
    {
        var photo = Question(StructuredQuestionType.Photo, "Foto") with
        {
            MinFiles = 1,
            MaxFiles = 1,
            Required = true,
            PhotoSource = StructuredPhotoSource.CameraOrGallery,
        };
        var built = WhatsAppFlowBuilder.Build(Version(photo));
        var key = WhatsAppFlowBuilder.FieldKey(photo.FieldId);

        var rejected = WhatsAppFlowReplyVerifier.Verify($$"""{ "{{key}}": {{media}} }""", built.Profile, built.FieldMapJson, "es", null);

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, rejected.Outcome);
        Assert.Equal(StructuredAnswerRules.FileRejectedCode, rejected.ErrorCode);
        Assert.Equal(photo.Label, rejected.ErrorFieldLabel);
        Assert.Null(rejected.Files);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(26 * KiB * KiB)]
    public void File_profile_rejects_a_map_without_a_valid_sealed_file_limit(int? limitBytes)
    {
        var photo = Question(StructuredQuestionType.Photo, "Foto") with { MinFiles = 0, MaxFiles = 2, PhotoSource = StructuredPhotoSource.CameraOrGallery };
        var built = WhatsAppFlowBuilder.Build(Version(photo) with { MaxFileBytes = 5 * KiB * KiB });
        var map = JsonNode.Parse(built.FieldMapJson)!.AsObject();
        if (limitBytes is int limit) map["MaxFileBytes"] = limit;
        else map.Remove("MaxFileBytes");

        var verified = WhatsAppFlowReplyVerifier.Verify("{}", built.Profile, map.ToJsonString(), "es", null);

        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.UnknownProfile, verified.Outcome);
    }

    private static StructuredFormQuestion Question(StructuredQuestionType type, string label) =>
        new(Guid.NewGuid(), type, label, null, false, null, null, null, null, null, null, []);

    private static StructuredFormVersion Version(params StructuredFormQuestion[] questions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 1, "VIS", "Visita", StructuredFormAudience.Both, "Enviar", questions, [], new string('a', 64));

    private static string? ScreenId(JsonElement screen) => screen.GetProperty("id").GetString();

    private static JsonElement Children(JsonElement screen) =>
        screen.GetProperty("layout").GetProperty("children")[0].GetProperty("children");

    private static JsonElement Footer(JsonElement screen)
    {
        var children = Children(screen);
        return children[children.GetArrayLength() - 1].GetProperty("on-click-action");
    }

    private static string AtSize(string json, int bytes) => json + new string(' ', bytes - Encoding.UTF8.GetByteCount(json));
}
