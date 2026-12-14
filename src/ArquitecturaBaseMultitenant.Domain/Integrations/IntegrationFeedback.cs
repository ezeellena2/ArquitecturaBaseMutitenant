using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Integrations;

/// <summary>Comentario sujeto a retención, sin copia en la auditoría.</summary>
public sealed class IntegrationFeedback : Entity, ITenantOwned, IGrowsWithoutBound
{
    public const int ToolMaxLength = 80;
    public const int TraceMaxLength = 100;

    private IntegrationFeedback() { }

    public Guid TenantId { get; private set; }
    public Guid CredentialId { get; private set; }
    public IntegrationFeedbackKind Kind { get; private set; }
    public string? Tool { get; private set; }
    [NotAudited]
    public string Detail { get; private set; } = string.Empty;
    [NotAudited]
    public string? TraceId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static IntegrationFeedback Create(Guid credentialId, IntegrationFeedbackKind kind, string? tool,
        string detail, string? traceId, DateTime createdAtUtc)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(credentialId, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);
        return new IntegrationFeedback
        {
            CredentialId = credentialId,
            Kind = kind,
            Tool = tool,
            Detail = detail,
            TraceId = traceId,
            CreatedAtUtc = createdAtUtc,
        };
    }
}
