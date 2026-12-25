using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>
/// Decide a qué organizaciones entra la baja, ejecuta la limpieza de cada una y luego purga credenciales y cierra la cuenta. Los
/// estados cacheados cambian con las generaciones que avanza cada commit (ADR 0052).
/// </summary>
internal sealed class AccountDeletionProcessor(IAccountDeletionRepository repository, IAccountDeletionTenantReader tenants,
    IUserRepository users, ILoginMethodRepository methods, ILoginMethodReader loginMethods,
    IEnumerable<IAccountDeletionParticipant> participants, AccountDeletionNotifier notifier)
{
    /// <summary>Lo que dura la reserva desde el reclamo y desde cada paso que la renueva.</summary>
    internal static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(15);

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
    private async Task<bool> RenewLeaseAsync(Guid userId, Guid leaseId, DateTime nowUtc, CancellationToken ct)
    {
        await methods.LockUserAsync(userId, ct);
        return await repository.RenewLeaseAsync(userId, leaseId, nowUtc, nowUtc + LeaseDuration, ct);
    }
}
