using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// El origen de una respuesta que llegó por un formulario mandado desde una conversación (E15, B7, 267 y precisión 10): la clave
/// <c>whatsapp:&lt;sesión&gt;</c> que deja la captura da quién lo mandó y cuándo. La conversación y su bandeja van solo si quien mira
/// puede atender esa bandeja («whatsapp.customers» o «whatsapp.internal», la misma regla que para tomar un chat). Para una credencial
/// MCP, se leen los permisos vigentes de sus roles de organización. Sin WhatsApp prendido
/// para la organización no hay origen: lo dice <see cref="IFeatureService"/>, como en los contactos.
/// </summary>
internal sealed class WhatsAppStructuredRecordOriginSource(IFeatureService features, IWhatsAppFlowSessionReader sessions,
    IPermissionService permissions, ICurrentUser user, IPayloadProtector protector, ITenantContext tenant,
    WhatsAppAssistantLabelResolver names) : IStructuredRecordOriginSource
{
    // La clave con que la captura guarda una respuesta de un formulario mandado por WhatsApp (E14, B9).
    private const string SourceKeyPrefix = "whatsapp:";
    private static readonly JsonSerializerOptions PrefillJson = new(JsonSerializerDefaults.Web);

    public async Task<StructuredRecordOrigin?> FindAsync(string sourceKey, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sourceKey);
        if (!sourceKey.StartsWith(SourceKeyPrefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(sourceKey.AsSpan(SourceKeyPrefix.Length), "D", out var sessionId)
            || !await features.IsEnabledAsync(WhatsAppFeature.Key, ct)
            || await sessions.FindOriginAsync(sessionId, ct) is not { } session)
            return null;

        var inbox = await CanSeeAsync(session.Inbox, ct)
            ? session.Inbox == WhatsAppInbox.Internal ? StructuredConversationInbox.Internal : StructuredConversationInbox.Customers
            : (StructuredConversationInbox?)null;
        return new StructuredRecordOrigin(session.SentByUserId, session.SentAtUtc, inbox is null ? null : session.ConversationId, inbox)
        {
            ByAssistant = session.SentByAssistant,
            AssistantName = session.SentByAssistant ? await names.HistoricalAsync(session.SentByAgentId, ct) : null,
            Proposed = ReadProposed(session.ProtectedPrefill),
            LocationRequested = session.LocationState is null ? null : session.SentAtUtc,
            LocationReceived = session.LocationState == WhatsAppFlowLocationState.Received ? session.LocationResolvedAtUtc : null,
            LocationSkipped = session.LocationState == WhatsAppFlowLocationState.Skipped ? session.LocationResolvedAtUtc : null,
        };
    }

    private IReadOnlyList<StructuredProposedValue> ReadProposed(string? encrypted)
    {
        if (encrypted is null) return [];
        try
        {
            var proposed = JsonSerializer.Deserialize<WhatsAppStoredPrefillValue[]>(protector.Unprotect(encrypted, tenant.RequiredTenantId), PrefillJson) ?? [];
            return [.. proposed.Select(value => new StructuredProposedValue(value.FieldId, value.Value, Corrected: false) { ItemId = value.ItemId })];
        }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException)
        {
            return [];
        }
    }

    private async Task<bool> CanSeeAsync(WhatsAppInbox inbox, CancellationToken ct)
    {
        var permission = WhatsAppMemberAccessObserver.AttendPermission(inbox);
        if (user.IntegrationCredentialId is { } credentialId)
        {
            var granted = await permissions.GetIntegrationPermissionsAsync(credentialId, ct);
            return granted.TenantId is not null && granted.Assigned.Contains(permission, StringComparer.Ordinal);
        }

        return user.UserId is { } userId && await permissions.HasPermissionAsync(userId, permission, ct);
    }
}
