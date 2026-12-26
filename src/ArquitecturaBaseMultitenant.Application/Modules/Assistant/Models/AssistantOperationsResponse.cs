using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Lectura inmutable de la política vigente; nunca incluye una clave.</summary>
public sealed record AssistantOperationsResponse
{
    public static AssistantOperationsResponse Default { get; } = new();
    public uint Version { get; init; }
    public Guid? AuthoringModelId { get; init; }
    /// <summary>Alguien guardó Funcionamiento. Hasta entonces, una tarea sin modelo de arranque sigue apagada; desde ahí, null toma el modelo general.</summary>
    public bool HasStoredPolicy { get; init; }
    public Guid? ChannelModelId { get; init; }
    public Guid? DocumentModelId { get; init; }
    public string SpeechModel { get; init; } = new AssistantOperationPolicy().SpeechModel;
    public bool HasSpeechKey { get; init; }
    public string? MaskedSpeechKeySuffix { get; init; }
    /// <summary>La clave guardada no se puede descifrar en esta copia: hay que reemplazarla. Solo lo mira la pantalla.</summary>
    public bool IsSpeechKeyUnreadable { get; init; }
    /// <summary>El modelo que pasó los casos de evaluación de cada tarea, según el arranque. Elegir otro se permite; la pantalla lo avisa.</summary>
    public Guid? EvaluatedAuthoringModelId { get; init; }
    public Guid? EvaluatedChannelModelId { get; init; }
    public Guid? EvaluatedDocumentModelId { get; init; }
    public int TurnTimeoutSeconds { get; init; } = 180;
    public int ProviderTimeoutSeconds { get; init; } = 30;
    public int UploadConcurrencyLimit { get; init; } = 4;
    public int UploadQueueLimit { get; init; } = 8;
    public int UploadQueuePerOrganization { get; init; } = 2;
    public int UploadBodyTimeoutSeconds { get; init; } = 120;

    /// <summary>Proyecta una política vigente con su estado de clave y respaldo de arranque desde una única regla compartida.</summary>
    public static AssistantOperationsResponse Project(uint version, AssistantOperationPolicy policy, bool hasStoredPolicy,
        bool hasStoredSpeechKey, string? maskedSpeechKeySuffix, bool hasSpeechKeyOverride, string? startupSpeechKey,
        bool isSpeechKeyUnreadable = false)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var fallback = !hasSpeechKeyOverride && !string.IsNullOrWhiteSpace(startupSpeechKey);
        return new AssistantOperationsResponse
        {
            Version = version,
            AuthoringModelId = policy.AuthoringModelId,
            ChannelModelId = policy.ChannelModelId,
            HasStoredPolicy = hasStoredPolicy,
            DocumentModelId = policy.DocumentModelId,
            SpeechModel = policy.SpeechModel,
            TurnTimeoutSeconds = policy.TurnTimeoutSeconds,
            ProviderTimeoutSeconds = policy.ProviderTimeoutSeconds,
            UploadConcurrencyLimit = policy.UploadConcurrencyLimit,
            UploadQueueLimit = policy.UploadQueueLimit,
            UploadQueuePerOrganization = policy.UploadQueuePerOrganization,
            UploadBodyTimeoutSeconds = policy.UploadBodyTimeoutSeconds,
            HasSpeechKey = hasStoredSpeechKey || fallback,
            MaskedSpeechKeySuffix = fallback ? startupSpeechKey![^Math.Min(4, startupSpeechKey!.Length)..] : maskedSpeechKeySuffix,
            IsSpeechKeyUnreadable = isSpeechKeyUnreadable,
        };
    }
}
