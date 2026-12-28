using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;

/// <summary>Claves opacas para cupos, documentos y contactos. Cada uso tiene su propio dominio de hash y conserva el formato de sus claves persistidas.</summary>
public interface IPrivacyKeyHasher
{
    string ForDataExportRecipient(Guid userId, Guid methodId, string destination);
    string ForRequestAddress(string? ipAddress);
    string ForAddress(string? ipAddress);
    string ForSubject(MessageQuotaScope scope, Guid id);
    string ForWhatsAppCodeAddress(string? ipAddress, string phoneNumberId, DateOnly dayUtc);
    string ForWindowQuotaSubject(Guid organizationId, WindowQuotaSubjectKind kind, Guid subjectId);
    string ForConversationTopicReporter(Guid organizationId, Guid topicId, Guid subjectId);
    string ForFormDocumentSignature(Guid organizationId, Guid definitionId, string values);
    string ForFormDocumentSimilarity(Guid organizationId, string normalizedTopic);
}

public enum WindowQuotaSubjectKind
{
    Account,
    Contact,
    Chat,
    Organization,
}
