using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Rechaza repetir el secreto y conserva el vínculo de la primera emisión para impedir un segundo efecto.</summary>
internal sealed class IntegrationCredentialReplayContributor(IntegrationCredentialScopeGuard scope,
    IIntegrationCredentialReader credentials, ICurrentUser currentUser, TimeProvider clock) : IDurableIdempotencyContributor
{
    internal const string ReferenceKind = "integration-credential-secret";

    public string Kind => ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken)
    {
        // Para un operador, el vínculo se guardó en su alcance global, con la organización como referencia.
        // En la organización, RLS acota la credencial guardada como referencia al alcance activo.
        var platform = currentUser.Access == Access.Platform;
        var entered = await scope.EnterForReadAsync(platform ? targetId : null, manages: true, cancellationToken);
        if (entered.IsFailure) return entered.Error;
        using var lease = entered.Value;
        if (!platform && await credentials.FindByIdAsync(targetId, clock.GetUtcNow().UtcDateTime, cancellationToken) is null)
            return IntegrationCredentialErrors.NotFound;
        return IntegrationCredentialErrors.SecretAlreadyIssued;
    }
}
