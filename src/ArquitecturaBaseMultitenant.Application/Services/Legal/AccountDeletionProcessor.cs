using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>
/// Toma la cuenta, decide a qué organizaciones entra la baja, ejecuta la limpieza de cada una y luego purga credenciales y cierra la
/// cuenta. Los estados cacheados cambian con las generaciones que avanza cada commit (ADR 0052).
/// </summary>
internal sealed class AccountDeletionProcessor(IAccountDeletionRepository repository, IAccountDeletionTenantReader tenants,
    IUserRepository users, ILoginMethodRepository methods, ILoginMethodReader loginMethods,
    IEnumerable<IAccountDeletionParticipant> participants, AccountDeletionNotifier notifier, IMessageQueue queue)
{
    /// <summary>Lo que dura la reserva desde el reclamo y desde cada paso que la renueva.</summary>
    internal static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(15);

    /// <summary>Lo que se espera para volver a intentar lo que falló: no se abandona, y tampoco se insiste cada medio minuto.</summary>
    internal static readonly TimeSpan FailureWait = TimeSpan.FromHours(1);

    /// <summary>Lo menos que le queda a un paso que empieza. Es más que lo que dura un aviso: nadie toma la cuenta mientras corre.</summary>
    private static readonly TimeSpan StepMargin = TimeSpan.FromMinutes(10);

    /// <summary>Lo que se espera a quien está escribiendo en la cuenta.</summary>
    private static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(30);

    internal async Task<AccountDeletionClaim?> ClaimAsync(Guid userId, DateTime nowUtc, CancellationToken ct)
    {
        var claim = new AccountDeletionClaim(userId, Guid.CreateVersion7());
        var notice = NoticeAt(userId, nowUtc + LeaseDuration);
        if (await repository.ClaimAsync(userId, claim.LeaseId, nowUtc, notice.DueUtc, ct))
        {
            await SendAsync(notice, nowUtc, ct);
            return claim;
        }

        // Le toca ahora, pero alguien está escribiendo en la cuenta: vuelve enseguida. Si le toca más tarde, ese aviso ya está.
        if (await repository.IsDueAsync(userId, nowUtc, ct)) await SendAsync(NoticeAt(userId, nowUtc + BusyWait), nowUtc, ct);
        return null;
    }

    internal Task PostponeAsync(AccountDeletionClaim claim, DateTime nowUtc, CancellationToken ct) =>
        MoveLeaseAsync(claim.UserId, claim.LeaseId, nowUtc, FailureWait, FailureWait, ct);

    /// <summary>
    /// Lo que solo puede dejar un miembro queda cubierto por su membresía: en una organización esa fila se conserva al quitarlo.
    /// Falta lo que quedó sin que lo fuera: las invitaciones a sus destinos y lo que declara cada participante. Un módulo bloquea la
    /// fila de la cuenta mientras escribe, así que el reclamo no la toma en el medio. Quien invita tiene solo el lock de la cuenta
    /// hasta que confirma: el plan lo toma, espera a esa invitación y la encuentra. Las siguientes ya ven la reserva y no se atan a
    /// la cuenta.
    /// </summary>
    internal async Task<Result<AccountDeletionWork>> PlanAsync(AccountDeletionClaim claim, DateTime nowUtc, CancellationToken ct)
    {
        if (!await RenewLeaseAsync(claim.UserId, claim.LeaseId, nowUtc, ct)) return AccountDeletionErrors.LeaseInvalid;
        var destinations = AccountDeletionPolicy.VerifiedDestinations(await loginMethods.ListByUserIdAsync(claim.UserId, ct));
        var organizations = new HashSet<Guid>();
        foreach (var participant in participants) organizations.UnionWith(await participant.ListOrganizationsAsync(claim.UserId, ct));
        return new AccountDeletionWork(claim.UserId, claim.LeaseId,
            await tenants.ListAsync(claim.UserId, destinations, organizations, ct));
    }

    internal async Task<Result> ProcessTenantAsync(AccountDeletionWork work, AccountDeletionTenantRow tenant, DateTime nowUtc, CancellationToken ct)
    {
        if (!await RenewLeaseAsync(work.UserId, work.LeaseId, nowUtc, ct)) return AccountDeletionErrors.LeaseInvalid;
        var context = new AccountDeletionContext(work.UserId, nowUtc, tenant.TenantId, tenant.Kind);
        foreach (var participant in participants) await participant.ExecuteAsync(context, ct);
        return Result.Success();
    }

    internal async Task<Result> CompleteAsync(AccountDeletionWork work, DateTime nowUtc, CancellationToken ct)
    {
        if (!await RenewLeaseAsync(work.UserId, work.LeaseId, nowUtc, ct)) return AccountDeletionErrors.LeaseInvalid;
        var account = await users.GetByIdAsync(work.UserId, ct);
        if (account is null) return AccountDeletionErrors.LeaseInvalid;
        var context = new AccountDeletionContext(work.UserId, nowUtc);
        foreach (var participant in participants) await participant.ExecuteAsync(context, ct);
        await notifier.DeletedAsync(account, await methods.ListByUserIdAsync(work.UserId, ct), nowUtc, ct);
        await repository.PurgeCredentialsAsync(work.UserId, ct);
        return await users.CompleteDeletionAsync(work.UserId, nowUtc, ct);
    }

    // Se renueva con lo que confirma cada paso: una baja larga no la pierde mientras avanza, y si el proceso se corta, vence.
    private Task<bool> RenewLeaseAsync(Guid userId, Guid leaseId, DateTime nowUtc, CancellationToken ct) =>
        MoveLeaseAsync(userId, leaseId, nowUtc, StepMargin, LeaseDuration, ct);

    /// <summary>
    /// La reserva y el aviso de su vencimiento van siempre juntos: si la copia se corta o la baja falla, ese aviso la retoma, y cualquier otro
    /// la encuentra tomada y termina. Así hay un solo intento en camino por cuenta, aunque los avisos se repitan.
    /// </summary>
    private async Task<bool> MoveLeaseAsync(Guid userId, Guid leaseId, DateTime nowUtc, TimeSpan margin, TimeSpan duration, CancellationToken ct)
    {
        await methods.LockUserAsync(userId, ct);
        var notice = NoticeAt(userId, nowUtc + duration);
        var lease = await repository.RenewLeaseAsync(userId, leaseId, nowUtc, nowUtc + margin, notice.DueUtc, ct);
        if (lease == AccountDeletionLease.Moved) await SendAsync(notice, nowUtc, ct);
        return lease != AccountDeletionLease.Lost;
    }

    private Task SendAsync(ProcessAccountDeletion notice, DateTime nowUtc, CancellationToken ct) => queue.SendAtAsync(notice, notice.DueUtc, nowUtc, ct);

    private static ProcessAccountDeletion NoticeAt(Guid userId, DateTime dueUtc) =>
        ProcessAccountDeletion.At(AccountDeletionStage.Account, userId, dueUtc);
}
