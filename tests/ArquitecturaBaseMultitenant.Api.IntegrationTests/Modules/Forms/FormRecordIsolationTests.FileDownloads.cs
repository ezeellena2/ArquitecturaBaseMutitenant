using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormRecordIsolationTests
{
    [Fact]
    public async Task File_routes_require_the_exact_private_link_and_deliver_only_the_verified_variant()
    {
        var (tenantId, capture, fieldId) = await CreateFileCaptureAsync();
        var staged = await StageFileAsync(tenantId, fieldId, 0);
        staged = staged with { File = staged.File with { FileName = "archivo\u202e.exe" } };
        var saved = await CaptureInScopeAsync(tenantId, capture with { Files = [staged] });
        Assert.True(saved.IsSuccess);
        var recordId = saved.Value.RecordId;
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var link = new NpgsqlCommand("""
            SELECT "FileId" FROM tenant."FormRecordFiles" WHERE "RecordId" = @record
            """, connection);
        link.Parameters.AddWithValue("record", recordId);
        var fileId = Assert.IsType<Guid>(await link.ExecuteScalarAsync(Ct));

        using var reader = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RecordsRead);
        var path = $"{FormsTestData.Forms}/{capture.DefinitionId}/records/{recordId}/files/{fileId}";
        await AssertInlineFileAsync(reader, path + "/content", FileMediaTypes.Png, "archivo.png", staged.File.StorageKey);
        await AssertInlineFileAsync(reader, path + "/thumbnail", FileMediaTypes.Jpeg, "archivo.jpg", staged.File.ThumbnailKey!);

        using var noRecords = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.Read);
        using var forbidden = await noRecords.GetAsync(path + "/content", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var anonymous = FormsTestData.Client(factory);
        using var unauthorized = await anonymous.GetAsync(path + "/content", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        var (otherReader, _, _) = await FormsTestData.BusinessAsync(factory, "Organización que no tiene el archivo");
        using (otherReader)
            await AssertFileNotFoundAsync(otherReader, path + "/content");
        await AssertFileNotFoundAsync(reader, $"{FormsTestData.Forms}/{Guid.NewGuid()}/records/{recordId}/files/{fileId}/content");
        await AssertFileNotFoundAsync(reader, $"{FormsTestData.Forms}/{capture.DefinitionId}/records/{Guid.NewGuid()}/files/{fileId}/thumbnail");
        await AssertFileNotFoundAsync(reader, $"{FormsTestData.Forms}/{capture.DefinitionId}/records/{recordId}/files/{Guid.NewGuid()}/content");

        await factory.Services.GetRequiredService<IFileStore>().DeleteAsync(staged.File.StorageKey, Ct);
        await AssertFileNotFoundAsync(reader, path + "/content");
    }

    private async Task AssertInlineFileAsync(HttpClient client, string path, string mediaType, string fileName, string storageKey)
    {
        using var response = await client.GetAsync(path, Ct);
        response.EnsureSuccessStatusCode();
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("inline", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(fileName, response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));

        await using var source = await factory.Services.GetRequiredService<IFileStore>().OpenReadAsync(storageKey, Ct);
        Assert.NotNull(source);
        using var expected = new MemoryStream();
        await source.CopyToAsync(expected, Ct);
        Assert.Equal(expected.ToArray(), await response.Content.ReadAsByteArrayAsync(Ct));
    }

    private static async Task AssertFileNotFoundAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: Ct);
        Assert.Equal(FormRecordErrors.FileNotFoundCode, body.GetProperty("code").GetString());
    }
}
