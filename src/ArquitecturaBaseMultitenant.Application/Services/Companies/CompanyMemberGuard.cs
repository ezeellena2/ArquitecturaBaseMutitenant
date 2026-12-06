using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Companies;

/// <summary>
/// Toma el lock de la cuenta y del miembro antes de leer su estado o tomar locks de empresa (<c>Account -> member -> company-admin</c>).
/// </summary>
/// <remarks>
/// KAN-311: es scoped y cada caso que lo usa corre una sola transacción por pedido (<see cref="CompanyMembershipService"/>,
/// <see cref="CompanyCreator"/>), así que lo que recuerda vale para esa transacción. La cuenta de un miembro se resuelve una
/// vez: si se vuelven a pedir sus locks (el servicio y su writer), no se relee, porque una cuenta vinculada en el medio se
/// tomaría después del miembro, al revés del orden, y chocaría con quien la tiene y espera al miembro (40P01).
/// </remarks>
internal sealed class CompanyMemberGuard(
    IMemberReader reader,
    IMemberRepository members,
    ILoginMethodRepository loginMethods)
{
    private readonly Dictionary<Guid, Guid?> _lockedAccounts = [];

    internal async Task LockByMemberIdAsync(Guid memberId, CancellationToken ct)
    {
        if (!_lockedAccounts.ContainsKey(memberId))
        {
            var userId = await reader.FindUserIdAsync(memberId, ct);
            if (userId is { } account) await loginMethods.LockUserAsync(account, ct);
            _lockedAccounts[memberId] = userId;
        }

        // Volver a tomarlo es el mismo advisory de la transacción.
        await members.LockAsync(memberId, ct);
    }

    internal async Task<Member?> LockAndGetByUserIdAsync(Guid userId, CancellationToken ct)
    {
        await loginMethods.LockUserAsync(userId, ct);
        var member = await members.GetByUserIdAsync(userId, ct);
        if (member is null) return null;
        await members.LockAsync(member.Id, ct);
        return member;
    }

    internal Task<Member?> GetByIdAsync(Guid memberId, CancellationToken ct) =>
        members.GetByIdAsync(memberId, ct);

    internal Task<MemberRow?> FindByUserIdAsync(Guid userId, CancellationToken ct) =>
        reader.FindByUserIdAsync(userId, ct);
}
