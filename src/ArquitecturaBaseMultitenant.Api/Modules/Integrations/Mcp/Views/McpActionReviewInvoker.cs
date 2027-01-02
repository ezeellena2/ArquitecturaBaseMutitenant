using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;

/// <summary>Lo revisado: la vista (o <c>null</c> si algo no se puede mostrar) y lo mismo, atado a quién y a qué, para sellarlo.</summary>
internal sealed record McpReviewed(AssistantActionViewResult? Result, McpSealedReview Seal);

/// <summary>
/// Revisa una acción en solo lectura, con los permisos de la credencial antes de leer y al entregar. Nunca escribe ni emite un
/// comprobante: eso lo pide la vista cuando la persona toca el botón.
/// </summary>
internal sealed class McpActionReviewInvoker(ICapabilityReadOnlyScope readOnly, IntegrationCapabilityCaller caller, ICurrentUser currentUser,
    ITenantContext tenant, IIntegrationCredentialReader credentials, McpToolResults results, TimeProvider clock)
{
    /// <summary>Lo que pidió la IA o lo que corrigió la persona.</summary>
    internal Task<Result<McpReviewed>> ReviewAsync(McpAction action, AssistantActionReviewInput input, CancellationToken ct) =>
        RunAsync(action, null, (Guid.NewGuid(), clock.GetUtcNow().UtcDateTime + McpReviewReceiptProtector.Validity), (source, inner) => AssistantActionReviewResolver.ResolveAsync(source, input, inner), ct);

    /// <summary>
    /// Lo ya sellado, leído otra vez por sus identificadores: sirve para comparar lo que se vio con lo que hay. Sigue siendo la misma
    /// revisión, con su clave y su vencimiento: pedir el comprobante no la alarga.
    /// </summary>
    internal Task<Result<McpReviewed>> ReadAgainAsync(McpAction action, McpSealedReview seal, CancellationToken ct) =>
        RunAsync(action, seal.CompanyId, (seal.AttemptKey, seal.ExpiresAtUtc), (source, inner) =>
            AssistantActionReviewResolver.CompleteAsync(source, seal.ToResolution(action.Definition), seal.Issues, inner), ct);

    private async Task<Result<McpReviewed>> RunAsync(McpAction action, Guid? companyId, (Guid Key, DateTime ExpiresAtUtc) attempt,
        Func<IAssistantActionSource, CancellationToken, Task<Result<AssistantActionPrepared>>> work, CancellationToken ct)
    {
        if (currentUser.IntegrationCredentialId is not { } credentialId || tenant.TenantId is not { } tenantId) return CapabilityErrors.NotAvailable;
        if (await ActionSaveInvoker.PermissionAsync(caller, action.Definition, companyId, ct) is { } denied) return denied;

        var prepared = await InReadOnlyAsync(action, work, ct);
        if (prepared.IsFailure) return prepared.Error;
        var connection = await credentials.FindByIdAsync(credentialId, clock.GetUtcNow().UtcDateTime, ct);
        // Los permisos pudieron cambiar mientras se leía: antes de entregar se miran de nuevo, también en la empresa que resultó.
        if (await ActionSaveInvoker.PermissionAsync(caller, action.Definition, prepared.Value.Resolution.CompanyId, ct) is { } revoked) return revoked;

        var result = AssistantActionViewBuilder.Build(action.Source, prepared.Value, attempt.ExpiresAtUtc, connection?.Name, MessageOf);
        var resolution = prepared.Value.Resolution;
        return new McpReviewed(result, new McpSealedReview(tenantId, credentialId, action.Definition.Key, action.Definition.Target?.ReadRoute,
            resolution.TargetId, resolution.BaseVersion, resolution.CompanyId, McpSealedReview.Seal(resolution.Values), resolution.References,
            prepared.Value.Inputs, prepared.Value.Issues, attempt.Key, attempt.ExpiresAtUtc, CultureInfo.CurrentUICulture.Name, HashOf(result, resolution),
            SubjectOf(result?.View.Proposal)));
    }

    /// <summary>Corre en el alcance de solo lectura con la fuente de ese alcance: una escritura adentro falla.</summary>
    internal async Task<Result<T>> InReadOnlyAsync<T>(McpAction action, Func<IAssistantActionSource, CancellationToken, Task<Result<T>>> work,
        CancellationToken ct)
    {
        try
        {
            return await readOnly.RunAsync<IEnumerable<IAssistantActionSource>, Result<T>>((sources, inner) =>
                work(sources.Single(source => source.GetType() == action.Source.GetType()
                    && source.Definitions.Any(definition => definition.Key == action.Definition.Key)), inner), ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested && readOnly.IsStatementTimeout(exception))
        {
            return ReportQueryErrors.Timeout;
        }
    }

    private string MessageOf(string code, string field) => ActionTexts.FindViewIssue(code, field) ?? results.TextOf(code);

    // El destino o, al crear, el primer texto de lo propuesto: el correo de la invitación, el nombre del rol.
    private static string? SubjectOf(AssistantActionViewProposal? proposal) => proposal?.Target?.Label
        ?? proposal?.Values.FirstOrDefault(value => value.Label is null && value.Value.ValueKind == JsonValueKind.String)?.Value.GetString();

    // Todo lo que la persona ve y lo que se guarda: un nombre, un permiso de un rol o un dato que cambie lo invalida.
    private string HashOf(AssistantActionViewResult? result, AssistantActionResolution resolution)
    {
        var proposal = result?.View.Proposal;
        var seen = results.ToViewJson(new
        {
            resolution.TargetId,
            resolution.BaseVersion,
            resolution.CompanyId,
            References = resolution.References.OrderBy(reference => reference.Kind, StringComparer.Ordinal).ThenBy(reference => reference.Id).ToArray(),
            proposal?.Values,
            proposal?.Target,
            proposal?.Details,
            proposal?.Effect,
        });
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(seen)));
    }
}
