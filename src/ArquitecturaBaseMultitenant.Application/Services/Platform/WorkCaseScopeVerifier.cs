using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Sella y abre las referencias de una consulta de casos. Todo lo que se entrega queda atado a su apertura: un caso, un cursor o una vista previa
/// de otra consulta no abre nada.
/// </summary>
internal sealed class WorkCaseScopeVerifier(IPayloadProtector protector, ICurrentUser currentUser, TimeProvider clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    // Subpropósito fijo de la referencia de la consulta. Lo demás usa el identificador de la apertura.
    private static readonly Guid ScopePurpose = new("7b1f4f0e-0d0b-4c9a-9a51-3f6f0b7f5d21");

    // Un sello de otra clase, o de una versión con otra forma, no se completa con valores vacíos: no abre.
    private static readonly JsonSerializerOptions Strict = new()
    {
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    internal WorkScopeResponse Issue(Guid eventId, Guid operatorId, Guid? tenantId, DateTime openedAtUtc)
    {
        // En segundos enteros: la base guarda menos decimales, y repetir la apertura tiene que dar el mismo vencimiento.
        var scope = new WorkCaseScope(eventId, operatorId, tenantId, openedAtUtc.AddTicks(-(openedAtUtc.Ticks % TimeSpan.TicksPerSecond)) + Lifetime);
        return new(protector.Protect(JsonSerializer.Serialize(scope), ScopePurpose), scope.ExpiresAtUtc);
    }

    internal WorkCaseScope? Open(string? reference) =>
        Read<WorkCaseScope>(reference, ScopePurpose) is { } scope && scope.OperatorId == currentUser.UserId
            && currentUser.Access == Access.Platform && scope.ExpiresAtUtc > clock.GetUtcNow().UtcDateTime ? scope : null;

    internal string Seal<T>(WorkCaseScope scope, T value) => protector.Protect(JsonSerializer.Serialize(value), scope.EventId);

    internal T? Open<T>(WorkCaseScope scope, string? reference) where T : class => Read<T>(reference, scope.EventId);

    private T? Read<T>(string? reference, Guid purpose) where T : class
    {
        if (string.IsNullOrWhiteSpace(reference) || protector.TryUnprotect(reference, purpose) is not { } json) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json, Strict);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

internal sealed record WorkCaseScope(Guid EventId, Guid OperatorId, Guid? TenantId, DateTime ExpiresAtUtc);

// Cada sello lleva su clase, para que uno no sirva en lugar de otro.
internal sealed record WorkCaseKey(string CaseFunction, Guid CaseId);

internal sealed record WorkCaseListPosition(string? ListFunction, string? ListState, DateTime SinceUtc, Guid LastId);

internal sealed record WorkCasePartPosition(Guid PartCaseId, int Offset);

internal sealed record WorkCasePreview(Guid PreviewCaseId, string Files, DateTime ExpiresAtUtc);
