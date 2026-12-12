using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class WhatsAppChatFileHttpContractTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("/api/organization/whatsapp/customers", "business", "whatsapp.customers", "feature:whatsapp")]
    [InlineData("/api/organization/whatsapp/internal", "business", "whatsapp.internal", "feature:whatsapp")]
    [InlineData("/api/platform/whatsapp", "platform", "platform.whatsapp.attend", "installed-management")]
    public void Each_active_inbox_describes_multipart_and_binary_files(string scope, string access, string permission, string gate)
    {
        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs/contracts/openapi.json")));
        var paths = contract.RootElement.GetProperty("paths");
        var conversation = scope + "/conversations/{id}";
        var upload = paths.GetProperty(conversation + "/attachments").GetProperty("post");
        var thumbnail = paths.GetProperty(conversation + "/files/{fileId}/thumbnail").GetProperty("get");
        var file = paths.GetProperty(conversation + "/files/{fileId}/content").GetProperty("get");
        foreach (var operation in new[] { upload, thumbnail, file })
        {
            Assert.Equal(access, operation.GetProperty("x-access").GetString());
            Assert.Equal(permission, Assert.Single(operation.GetProperty("x-permissions").EnumerateArray()).GetString());
            Assert.Equal(gate, operation.GetProperty("x-module-gate").GetString());
        }

        Assert.Equal("DurableReference", upload.GetProperty("x-idempotency-mode").GetString());
        Assert.Equal("application/json", Assert.Single(upload.GetProperty("responses").GetProperty("202").GetProperty("content").EnumerateObject()).Name);
        var multipart = upload.GetProperty("requestBody").GetProperty("content").GetProperty("multipart/form-data").GetProperty("schema");
        Assert.Equal("file", Assert.Single(multipart.GetProperty("required").EnumerateArray()).GetString());
        var properties = multipart.GetProperty("properties");
        Assert.Equal("binary", properties.GetProperty("file").GetProperty("format").GetString());
        Assert.Equal(1024, properties.GetProperty("text").GetProperty("maxLength").GetInt32());
        Assert.Equal("binary", thumbnail.GetProperty("responses").GetProperty("200").GetProperty("content")
            .GetProperty("image/jpeg").GetProperty("schema").GetProperty("format").GetString());
        Assert.True(file.GetProperty("responses").TryGetProperty("206", out _));
        Assert.False(thumbnail.GetProperty("responses").TryGetProperty("501", out _));
        Assert.False(file.GetProperty("responses").TryGetProperty("501", out _));
        Assert.DoesNotContain(paths.EnumerateObject(), path => path.Name.StartsWith("/api/me/whatsapp/", StringComparison.Ordinal)
            && (path.Name.EndsWith("/attachments", StringComparison.Ordinal) || path.Name.Contains("/files/", StringComparison.Ordinal)));
    }

    [Fact]
    public void Personal_projection_omits_file_metadata_even_if_the_inbox_message_has_it()
    {
        var formMessage = new WhatsAppChatMessageFormResponse(Guid.Empty, "Form", 1, WhatsAppMessageFormState.Receiving,
            null, null, null, null, true)
        {
            FormId = Guid.Empty,
            RecordId = Guid.Empty,
            Files = [],
            FileCount = 1,
            Retrying = true,
        };
        formMessage = formMessage with
        {
            Values =
            [
                new(Guid.NewGuid(), "Foto privada", WhatsAppFormValueType.Photo, null, null, null, null),
                new(Guid.NewGuid(), "Documento privado", WhatsAppFormValueType.Document, null, null, null, null),
                new(Guid.NewGuid(), "Nombre", WhatsAppFormValueType.ShortText, JsonSerializer.SerializeToElement("Ana"), null, null, null),
            ],
        };
        var messages = new WhatsAppChatMessageResponse(Guid.Empty, WhatsAppChatMessageKind.Media, WhatsAppMessageDirection.Inbound,
            null, null, WhatsAppMediaKind.Image, WhatsAppChatMessageStatus.Received, null, default)
        {
            File = new WhatsAppChatFileResponse(Guid.Empty, "private.jpg", WhatsAppChatFileKind.Image, "image/jpeg", 1, WhatsAppChatFileState.Stored, true),
            Form = formMessage,
        };
        var operational = JsonSerializer.SerializeToElement(formMessage, WebJson);
        Assert.True(operational.GetProperty("retrying").GetBoolean());
        var current = JsonSerializer.SerializeToElement(formMessage with { Retrying = null }, WebJson);
        Assert.False(current.TryGetProperty("retrying", out _));

        var personal = JsonSerializer.SerializeToElement(messages.WithoutFiles(), WebJson);
        Assert.False(personal.TryGetProperty("file", out _));
        var form = personal.GetProperty("form");
        var value = Assert.Single(form.GetProperty("values").EnumerateArray());
        Assert.Equal("Ana", value.GetProperty("value").GetString());
        foreach (var name in new[] { "formId", "recordId", "files", "fileCount", "retrying" })
            Assert.False(form.TryGetProperty(name, out _));

        var stored = WhatsAppLinkedFormCard.Serialize(Guid.NewGuid(), formMessage);
        Assert.DoesNotContain("Foto privada", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("Documento privado", stored, StringComparison.Ordinal);
        using var storedJson = JsonDocument.Parse(stored);
        Assert.False(storedJson.RootElement.GetProperty("card").TryGetProperty("formId", out _));
        Assert.False(storedJson.RootElement.GetProperty("card").TryGetProperty("files", out _));
    }

    [Fact]
    public void Personal_schema_does_not_offer_the_file_metadata_of_the_operational_conversation()
    {
        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs/contracts/openapi.json")));
        var schemas = contract.RootElement.GetProperty("components").GetProperty("schemas");
        var messagePage = Resolve(schemas, schemas.GetProperty("PersonalWhatsAppConversationDetailResponse")
            .GetProperty("properties").GetProperty("messages"));
        var messages = Resolve(schemas, messagePage.GetProperty("properties").GetProperty("items").GetProperty("items"));
        var properties = messages.GetProperty("properties");
        Assert.False(properties.TryGetProperty("file", out _));
        var formReference = Assert.Single(properties.GetProperty("form").GetProperty("oneOf").EnumerateArray(),
            item => item.TryGetProperty("$ref", out _));
        var form = Resolve(schemas, formReference).GetProperty("properties");
        foreach (var name in new[] { "formId", "recordId", "files", "fileCount", "retrying" })
            Assert.False(form.TryGetProperty(name, out _));

        var operationalForm = schemas.GetProperty("WhatsAppChatMessageFormResponse");
        Assert.DoesNotContain(operationalForm.GetProperty("required").EnumerateArray(), field => field.GetString() == "retrying");
        Assert.Equal("boolean", operationalForm.GetProperty("properties").GetProperty("retrying").GetProperty("type").GetString());
        var valueTypes = schemas.GetProperty("WhatsAppFormValueType").GetProperty("enum").EnumerateArray()
            .Select(value => value.GetString()).ToArray();
        Assert.Contains("Photo", valueTypes);
        Assert.Contains("Document", valueTypes);
    }

    private static JsonElement Resolve(JsonElement schemas, JsonElement reference) =>
        schemas.GetProperty(reference.GetProperty("$ref").GetString()!.Split('/')[^1]);

    [Fact]
    public void The_multipart_limits_include_the_largest_file_and_its_overhead()
    {
        var attachment = typeof(WhatsAppConversationsControllerBase).GetMethod(nameof(WhatsAppConversationsControllerBase.SendAttachment));
        Assert.NotNull(attachment);
        var requestLimit = Assert.Single(attachment.GetCustomAttributesData(), data => data.AttributeType == typeof(RequestSizeLimitAttribute));
        var bytes = Assert.IsType<long>(requestLimit.ConstructorArguments[0].Value);
        var formLimit = attachment.GetCustomAttribute<RequestFormLimitsAttribute>();
        Assert.NotNull(formLimit);
        Assert.Equal(WhatsAppChatFileBase.MaxBytes + 64L * 1024, bytes);
        Assert.Equal(bytes, formLimit.MultipartBodyLengthLimit);
    }
}
