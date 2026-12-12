using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormFileQuestionTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    [Theory]
    [InlineData("Photo", 1, 4, "CameraOnly", true)]
    [InlineData("Document", 0, 7, null, false)]
    public void Draft_keeps_attachment_options_and_derives_required_from_the_minimum(string type, int min, int max, string? source, bool required)
    {
        var result = Create(type, min, max, source, !required);

        Assert.True(result.IsSuccess);
        var question = Assert.Single(result.Value.ReadDraft().Questions);
        Assert.Equal(required, question.Required);
        var stored = JsonSerializer.SerializeToElement(question, Json);
        Assert.Equal(min, stored.GetProperty("minFiles").GetInt32());
        Assert.Equal(max, stored.GetProperty("maxFiles").GetInt32());
        Assert.Equal(source, stored.GetProperty("photoSource").GetString());
    }

    [Theory]
    [InlineData("Photo", -1, 2, "CameraOrGallery")]
    [InlineData("Photo", 2, 1, "CameraOnly")]
    [InlineData("Photo", 0, 0, "CameraOnly")]
    [InlineData("Photo", 0, 11, "CameraOnly")]
    [InlineData("Photo", 0, 1, null)]
    [InlineData("Photo", 0, 1, "100")]
    [InlineData("Document", 0, 1, "CameraOnly")]
    [InlineData("ShortText", 0, 1, null)]
    public void Draft_rejects_invalid_attachment_options(string type, int min, int max, string? source)
    {
        var result = Create(type, min, max, source, false);

        Assert.True(result.IsFailure);
        Assert.Equal(FormDraftErrors.QuestionInvalidCode, result.Error.Code);
    }

    [Fact]
    public void A_version_without_a_sealed_file_size_uses_the_original_25_mib_limit()
    {
        var definition = Create("Document", 0, 1, null, false).Value;
        var actor = Guid.CreateVersion7();
        var nowUtc = new DateTime(2026, 12, 9, 20, 0, 0, DateTimeKind.Utc);
        var legacy = FormVersion.Seal(definition, 1, actor, nowUtc).Value;
        var current = FormVersion.Seal(definition, 2, actor, nowUtc, 7 * FormFileLimits.BytesPerMiB).Value;

        Assert.Null(legacy.MaxFileBytes);
        Assert.Equal(25 * FormFileLimits.BytesPerMiB, legacy.ReadMaxFileBytes());
        Assert.Equal(7 * FormFileLimits.BytesPerMiB, current.ReadMaxFileBytes());
    }

    private static Result<FormDefinition> Create(string type, int min, int max, string? source, bool required)
    {
        var question = JsonSerializer.Deserialize<FormDraftQuestionInput>(JsonSerializer.Serialize(new
        {
            Type = type,
            Label = "Comprobante",
            Required = required,
            PhotoSource = source,
            MinFiles = min,
            MaxFiles = max,
        }), Json)!;
        return FormDefinition.Create("Pedido", "PED", FormAudience.Both, "Enviar", [question], []);
    }
}
