using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Security;

internal sealed class PrivacyKeyHasher(IOptions<LoginCodeHashOptions> options) : IPrivacyKeyHasher
{
    private readonly byte[] _key = Convert.FromBase64String(options.Value.HashKey);

    public string ForDataExportRecipient(Guid userId, Guid methodId, string destination) =>
        Convert.ToHexStringLower(Hash("data-export-recipient:v1", userId, methodId, destination));

    public string ForRequestAddress(string? ipAddress) =>
        Convert.ToHexStringLower(Hash("rate-limit-ip:v1", IpAddressKey.Normalize(ipAddress)).AsSpan(0, 16));

    public string ForAddress(string? ipAddress) => ForMessageQuota(MessageQuotaScope.CodeIp, IpAddressKey.Normalize(ipAddress));

    public string ForSubject(MessageQuotaScope scope, Guid id)
    {
        if (scope is MessageQuotaScope.Global or MessageQuotaScope.CodeIp or MessageQuotaScope.WhatsAppInvitationGlobal)
            throw new ArgumentOutOfRangeException(nameof(scope), "The global and the address quotas have no subject.");
        if (id == Guid.Empty) throw new ArgumentException("The subject is required.", nameof(id));
        return ForMessageQuota(scope, id.ToString("D", CultureInfo.InvariantCulture));
    }

    public string ForWhatsAppCodeAddress(string? ipAddress, string phoneNumberId, DateOnly dayUtc) =>
        Convert.ToBase64String(Hash("whatsapp-code-quota-ip:v1", phoneNumberId, dayUtc.DayNumber, IpAddressKey.Normalize(ipAddress)));

    public string ForWindowQuotaSubject(Guid organizationId, WindowQuotaSubjectKind kind, Guid subjectId)
    {
        if (organizationId == Guid.Empty) throw new ArgumentException("The organization is required.", nameof(organizationId));
        if (subjectId == Guid.Empty || kind == WindowQuotaSubjectKind.Organization && subjectId != organizationId)
            throw new ArgumentException("A valid subject is required.", nameof(subjectId));
        var subjectKind = kind switch
        {
            WindowQuotaSubjectKind.Account => "account",
            WindowQuotaSubjectKind.Contact => "contact",
            WindowQuotaSubjectKind.Chat => "chat",
            WindowQuotaSubjectKind.Organization => "organization",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        return Convert.ToHexStringLower(Hash("window-quota-subject:v1",
            organizationId.ToString("D", CultureInfo.InvariantCulture), subjectKind, subjectId.ToString("D", CultureInfo.InvariantCulture)));
    }

    public string ForConversationTopicReporter(Guid organizationId, Guid topicId, Guid subjectId) =>
        Convert.ToHexStringLower(Hash("conversation-topic-reporter:v1", organizationId, topicId, subjectId));

    public string ForFormDocumentSignature(Guid organizationId, Guid definitionId, string values) =>
        Convert.ToHexStringLower(Hash("forms-document-signature:v1", organizationId, definitionId, values));

    public string ForFormDocumentSimilarity(Guid organizationId, string normalizedTopic) =>
        Convert.ToHexStringLower(Hash("forms-document-similarity:v1", organizationId, normalizedTopic));

    private string ForMessageQuota(MessageQuotaScope scope, string value) =>
        Convert.ToHexStringLower(Hash("message-quota:v1", scope.ToString(), value));

    private byte[] Hash(params object[] fields) => HMACSHA256.HashData(_key, JsonSerializer.SerializeToUtf8Bytes(fields));
}
