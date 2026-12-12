using System.Globalization;
using System.Net.Http.Headers;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Pdf;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>Sube exclusivamente la muestra propia de la app, sin datos de una organización.</summary>
internal static class WhatsAppTemplateDocumentUpload
{
    private const string MediaType = "application/pdf";
    private const string UploadPrefix = "upload:";
    private static readonly Lazy<byte[]> Sample = new(CreateSample);

    internal static async Task<Result<string>> UploadAsync(HttpClient client, WhatsAppOptions options, string token, CancellationToken ct)
    {
        if (!options.EnableDocumentTemplateCreation)
            return WhatsAppErrors.NumberMetaRejected("document_templates_disabled");
        if (string.IsNullOrWhiteSpace(options.AppId))
            return WhatsAppErrors.NumberMetaRejected("app_not_configured");

        var bytes = Sample.Value;
        var path = Uri.EscapeDataString(options.AppId) + "/uploads?file_name=sample.pdf&file_type=" + Uri.EscapeDataString(MediaType)
            + "&file_length=" + bytes.Length.ToString(CultureInfo.InvariantCulture);
        var session = await WhatsAppMetaGraphClient.SendAsync(client, options.GraphApiVersion, HttpMethod.Post, path, token, null, null, ct);
        if (session.IsFailure) return session.Error;
        using var opened = session.Value;
        var uploadPath = SessionPath(WhatsAppMetaJson.Text(opened.RootElement, "id"));
        if (uploadPath is null) return WhatsAppErrors.NumberMetaRejected("invalid_response");

        using var request = new HttpRequestMessage(HttpMethod.Post, options.GraphApiVersion + "/" + uploadPath);
        request.Headers.Authorization = new AuthenticationHeaderValue("OAuth", token);
        request.Headers.Add("file_offset", "0");
        request.Content = new ByteArrayContent(bytes);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(MediaType);
        var uploaded = await WhatsAppMetaGraphClient.SendAsync(client, request, null, ct);
        if (uploaded.IsFailure) return uploaded.Error;
        using var document = uploaded.Value;
        return WhatsAppMetaJson.Text(document.RootElement, "h") is { Length: > 0 and <= 2048 } handle
            ? handle : WhatsAppErrors.NumberMetaRejected("invalid_response");
    }

    private static string? SessionPath(string? id)
    {
        if (id is not { Length: > 7 and <= 2048 } || !id.StartsWith(UploadPrefix, StringComparison.Ordinal))
            return null;

        var parts = id[UploadPrefix.Length..].Split('?', 2);
        if (parts[0].Length == 0) return null;
        var path = UploadPrefix + Uri.EscapeDataString(parts[0]);
        if (parts.Length == 1) return path;
        const string signature = "sig=";
        if (!parts[1].StartsWith(signature, StringComparison.Ordinal) || parts[1].Length == signature.Length)
            return null;
        return path + "?" + signature + Uri.EscapeDataString(Uri.UnescapeDataString(parts[1][signature.Length..]));
    }

    private static byte[] CreateSample()
    {
        var (document, section) = PdfRenderer.CreateA4Document("Sample document");
        section.AddParagraph("PDF");
        using var rendered = PdfRenderer.Render(document);
        return rendered.ToArray();
    }
}
