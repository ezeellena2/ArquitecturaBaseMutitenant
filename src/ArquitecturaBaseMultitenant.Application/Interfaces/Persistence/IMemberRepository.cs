using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Obtiene y agrega membresías privadas bajo el alcance y la transacción del tenant activo.</summary>
public interface IMemberRepository
{
    Task LockAsync(Guid memberId, CancellationToken cancellationToken);
    Task LockUserAsync(Guid userId, CancellationToken cancellationToken);
    Task LockUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
    Task<Member?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken);
    Task<Member?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<Member?> GetByIdAsync(Guid id, uint expectedVersion, CancellationToken cancellationToken);

    void Add(Member member);
    void MarkUpdated(Member member);
}
