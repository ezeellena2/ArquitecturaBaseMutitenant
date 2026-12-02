using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Suspende, reactiva o cierra las sesiones de una cuenta desde Plataforma. Cada acción exige motivo y no lleva
/// versión: la fila de la cuenta cambia con cualquier escritura (un ingreso, los intentos fallidos, el sello de
/// seguridad) y su versión daría un 409 falso. La protege el estado de cada transición: dentro de la transacción
/// toma los locks, relee la cuenta y aplica las reglas (suspender solo una cuenta activa, reactivar solo una
/// suspendida); una acción repetida o contradictoria recibe el error de estado. Guarda el cambio con su
/// SecurityEvent. Suspender y cerrar sesiones revoca todos los accesos; la caché de estado se invalida después del
/// commit. No hay avisos previstos para estas acciones. Suspender avisa a los módulos con <see cref="PlatformAccessNotifier"/>
/// (KAN-82): lo de Plataforma de un operador, en la transacción; lo de cada organización, después del commit.
/// </summary>
internal sealed class PlatformAccountStateService(IUserRepository users, ISignInService sessions,
    ILoginMethodRepository accounts, PlatformOperatorGuard operators, PlatformDelegationGuard delegation,
    PlatformAuditWriter audit, PlatformAccessNotifier access, ICurrentUser currentUser, IUnitOfWork unitOfWork,
    IRequestValidator validator, TimeProvider clock, ILogger<PlatformAccountStateService> logger) : IPlatformAccountStateService
{
    private enum Change { Suspend, Reactivate, RevokeSessions }

    public Task<Result> SuspendAsync(Guid accountId, PlatformAccountReasonRequest request, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "SuspendPlatformAccount", () =>
            ChangeAsync(accountId, request, Change.Suspend, ct));

    public Task<Result> ReactivateAsync(Guid accountId, PlatformAccountReasonRequest request, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ReactivatePlatformAccount", () =>
            ChangeAsync(accountId, request, Change.Reactivate, ct));

    public Task<Result> RevokeSessionsAsync(Guid accountId, PlatformAccountReasonRequest request, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RevokePlatformAccountSessions", () =>
            ChangeAsync(accountId, request, Change.RevokeSessions, ct));

    private async Task<Result> ChangeAsync(Guid accountId, PlatformAccountReasonRequest request, Change change,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        // Un operador administra su propia cuenta desde Mi cuenta, no desde Plataforma.
        if (currentUser.UserId == accountId) return UserErrors.CannotModifySelf;
        var result = await unitOfWork.ExecuteInTransactionAsync(tx => ChangeCoreAsync(accountId, request, change, tx),
            CommitPolicy.OnSuccess, ct);
        // KAN-82: lo de cada organización va después del commit, ya guardado el SecurityEvent y sin una transacción abierta
        // (regla 5), una organización por vez en su alcance. Confirmada la suspensión, que el pedido se corte no la deja a medias.
        if (change == Change.Suspend && result.IsSuccess) await access.AccountSuspendedAsync(accountId, CancellationToken.None);
        return result;
    }

    private async Task<Result> ChangeCoreAsync(Guid accountId, PlatformAccountReasonRequest request, Change change,
        CancellationToken ct)
    {
        // Lock global de operadores antes que el de la cuenta, en el mismo orden que el resto de Plataforma.
        if (change == Change.Suspend && await operators.CheckAnotherManagerRemainsAsync(accountId, ct) is { IsFailure: true } kept)
            return kept;
        await accounts.LockUserAsync(accountId, ct);
        var account = await users.GetByIdAsync(accountId, ct);
        if (account is null) return UserErrors.NotFound;
        // Sin versión: bajo el lock manda el estado. Una cuenta eliminada no cambia, suspender exige una activa y
        // reactivar una suspendida (ApplicationUser); cualquier otro caso es el error de estado, no un conflicto.
        if (account.Status == UserStatus.Deleted) return UserErrors.InvalidTransition;
        // ADR 0042: una invitación de operador sin aceptar solo se reenvía o se revoca.
        if (account.HasPendingOperatorInvitation) return PlatformOperatorErrors.InvitationPending;
        // ADR 0061: suspender o reactivar a un operador pide tener todos sus permisos; cerrar sesiones, no.
        if (change != Change.RevokeSessions
            && await delegation.CheckActOnAsync(accountId, ct) is { IsFailure: true } denied)
            return denied;

        var after = account.Status;
        switch (change)
        {
            case Change.Suspend:
                if (await users.SuspendAsync(accountId, ct) is { IsFailure: true } suspended) return suspended;
                after = UserStatus.Suspended;
                // KAN-82: un operador suspendido ya no atiende; lo de Plataforma se suelta en esta misma transacción.
                if (account.IsPlatformOperator) await access.OperatorAccessChangedAsync(accountId, [], ct);
                break;
            case Change.Reactivate:
                var reactivated = await users.ReactivateAsync(accountId, ct);
                if (reactivated.IsFailure) return reactivated.Error;
                after = reactivated.Value;
                break;
        }

        if (change != Change.Reactivate) await sessions.RevokeSessionsAsync(accountId, ct);
        var changes = new SecurityEventChanges();
        changes.AddEnum("status", account.Status, after);
        audit.RecordAccount(accountId, change switch
        {
            Change.Suspend => SecurityEventType.AccountSuspended,
            Change.Reactivate => SecurityEventType.AccountReactivated,
            _ => SecurityEventType.AccountSessionsRevoked,
        }, request.Reason!, changes);
        return Result.Success();
    }
}
