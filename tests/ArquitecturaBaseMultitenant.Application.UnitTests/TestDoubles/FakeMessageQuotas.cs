using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;

/// <summary>Los contadores por hora de los topes de mensajes en memoria, con los locks que se pidieron, en orden.</summary>
internal sealed class FakeMessageQuotaRepository : IMessageQuotaRepository
{
    public Dictionary<(MessageQuotaScope Scope, string Key, DateTime Hour), int> Counts { get; } = [];

    public List<IReadOnlyCollection<MessageQuotaKey>> Locks { get; } = [];

    public int Total(MessageQuotaScope scope) => Counts.Where(pair => pair.Key.Scope == scope).Sum(pair => pair.Value);

    public Task LockAsync(IReadOnlyCollection<MessageQuotaKey> keys, CancellationToken cancellationToken)
    {
        Locks.Add(keys);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MessageQuotaHour>> ListAsync(MessageQuotaKey key, DateTime fromHourUtc,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MessageQuotaHour>>([.. Counts
            .Where(pair => pair.Key.Scope == key.Scope && pair.Key.Key == key.KeyHash && pair.Key.Hour >= fromHourUtc)
            .Select(pair => new MessageQuotaHour(pair.Key.Hour, pair.Value))]);

    public Task IncrementAsync(MessageQuotaKey key, DateTime hourUtc, int amount, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(amount, 1);
        Counts[(key.Scope, key.KeyHash, hourUtc)] = Counts.GetValueOrDefault((key.Scope, key.KeyHash, hourUtc)) + amount;
        return Task.CompletedTask;
    }
}

/// <summary>Una clave legible por alcance y valor: los tests ven qué contador sumó.</summary>
internal sealed class FakePrivacyKeyHasher : IPrivacyKeyHasher
{
    public string ForDataExportRecipient(Guid userId, Guid methodId, string destination) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"export:{userId:D}:{methodId:D}:{destination}")));

    public string ForRequestAddress(string? ipAddress) => ForAddress(ipAddress);

    public string ForWhatsAppCodeAddress(string? ipAddress, string phoneNumberId, DateOnly dayUtc) =>
        Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(ipAddress ?? "unknown")));

    public string ForAddress(string? ipAddress) => "ip:" + (ipAddress ?? "unknown");

    public string ForSubject(MessageQuotaScope scope, Guid id) => scope + ":" + id;

    public string ForWindowQuotaSubject(Guid organizationId, WindowQuotaSubjectKind kind, Guid subjectId) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"{organizationId:D}:{kind}:{subjectId:D}")));

    public string ForConversationTopicReporter(Guid organizationId, Guid topicId, Guid subjectId) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"topic:{organizationId:D}:{topicId:D}:{subjectId:D}")));

    public string ForFormDocumentSignature(Guid organizationId, Guid definitionId, string values) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"document:{organizationId:D}:{definitionId:D}:{values}")));

    public string ForFormDocumentSimilarity(Guid organizationId, string normalizedTopic) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"document-topic:{organizationId:D}:{normalizedTopic}")));
}
