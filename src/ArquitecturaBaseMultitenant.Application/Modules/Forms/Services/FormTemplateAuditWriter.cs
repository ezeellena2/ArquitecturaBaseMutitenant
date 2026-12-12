using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormTemplateAuditWriter(ICurrentUser user, ISecurityEventRepository events, TimeProvider time, IRequestInfo request)
{
    public Guid OperatorId => user.Access == Access.Platform && user.UserId is { } id ? id
        : throw new InvalidOperationException("An authenticated platform operator is required.");

    public void RecordTemplate(Guid templateId, string reason, SecurityEventChanges changes) =>
        Record("forms.template", templateId, reason, changes);

    public void RecordCategory(Guid categoryId, string reason, SecurityEventChanges changes) =>
        Record("forms.templateCategory", categoryId, reason, changes);

    private void Record(string subject, Guid id, string reason, SecurityEventChanges changes)
    {
        changes.AddSubject(subject, id);
        events.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.PlatformOperator, OperatorId, reason, time.GetUtcNow().UtcDateTime)
            .WithEvidence(changes, request.IpAddress));
    }
}
