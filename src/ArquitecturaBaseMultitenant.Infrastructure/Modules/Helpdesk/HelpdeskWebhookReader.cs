using System.Buffers;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Verifica la firma sobre bytes intactos y el destino SOP compartido antes de consultar ningún pedido.</summary>
internal sealed class HelpdeskWebhookReader(IOptions<HelpdeskOptions> options, IJiraConnectionRepository? connection = null) : IHelpdeskWebhookReader
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        PropertyNameCaseInsensitive = false,
    };

    public async Task<Result<HelpdeskSignal?>> ReadAsync(Stream body, string? signature, CancellationToken ct)
    {
        var config = options.Value;
        var secret = config.Jira.WebhookSecret;
        if (string.IsNullOrWhiteSpace(secret)) return Error.NotFound("Http.NotFound", "Webhook not configured.");
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int count;
        while ((count = await body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + count > IHelpdeskWebhookReader.MaximumBytes) return HelpdeskRequestErrors.WebhookPayloadTooLarge;
            buffer.Write(chunk, 0, count);
        }

        var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
        if (!Authentic(bytes, secret, signature)) return HelpdeskRequestErrors.InvalidSignature;
        try
        {
            var notice = JsonSerializer.Deserialize<Notice>(bytes, Json);
            var site = connection is null ? null : await connection.FindSiteAsync(ct);
            return Result.Success(ForThisSite(notice, config, site ?? config.Jira.BaseUrl));
        }
        catch (JsonException)
        {
            // Firmada pero sin una referencia utilizable. No hay motivo para pedirle que la reenvíe.
            return Result.Success<HelpdeskSignal?>(null);
        }
    }

    private static bool Authentic(ReadOnlySpan<byte> content, string key, string? header)
    {
        const string algorithm = "sha256=";
        if (header is null || header.Length != algorithm.Length + HMACSHA256.HashSizeInBytes * 2
            || !header.StartsWith(algorithm, StringComparison.Ordinal)) return false;
        Span<byte> supplied = stackalloc byte[HMACSHA256.HashSizeInBytes];
        if (Convert.FromHexString(header.AsSpan(algorithm.Length), supplied, out _, out var written) != OperationStatus.Done
            || written != supplied.Length) return false;
        var digest = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), content);
        return CryptographicOperations.FixedTimeEquals(supplied, digest);
    }

    private static HelpdeskSignal? ForThisSite(Notice? notice, HelpdeskOptions config, string? baseUrl)
    {
        if (notice?.WebhookEvent is not ("jira:issue_created" or "jira:issue_updated" or "jira:issue_deleted")
            || notice.Timestamp <= 0 || notice.Timestamp > DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
            || notice.Issue is not { Id: { Length: > 0 } id, Key: { } key, Fields: { } fields } issue
            || !id.All(char.IsAsciiDigit) || config.Jira.ProjectKey != "SOP" || fields.Project?.Key != config.Jira.ProjectKey
            || !key.StartsWith("SOP-", StringComparison.Ordinal) || key.Length <= 4 || !key[4..].All(char.IsAsciiDigit)
            || string.IsNullOrWhiteSpace(config.CustomerLabel) || fields.Labels is null
            || !HelpdeskTicketTarget.TryFromLabels(fields.Labels, config.CustomerLabel, out var target)) return null;

        var site = baseUrl?.TrimEnd('/');
        if (string.IsNullOrEmpty(site) || issue.Self != $"{site}/rest/api/2/issue/{id}" && issue.Self != $"{site}/rest/api/3/issue/{id}")
            return null;
        var change = new HelpdeskTicketChange(target, id, DateTimeOffset.FromUnixTimeMilliseconds(notice.Timestamp).UtcDateTime);
        return new HelpdeskSignal(change, key, notice.WebhookEvent == "jira:issue_deleted");
    }

    private sealed record Notice(string? WebhookEvent, long Timestamp, Issue? Issue);
    private sealed record Issue(string? Id, string? Key, string? Self, Fields? Fields);
    private sealed record Fields(Project? Project, string[]? Labels);
    private sealed record Project(string? Key);
}
