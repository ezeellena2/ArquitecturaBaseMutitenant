using System.Buffers.Binary;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// El ciclo de un trabajo periódico que corre una vez entre copias (concurrencia, «Varias copias»): la copia que toma el lugar del
/// ciclo en <see cref="IExclusiveSlots"/> lo corre y lo conserva hasta el ciclo siguiente, así ni otra copia ni ella lo repiten. Lo
/// suelta si la vuelta falla (lanza o dice que no terminó) o la copia se apaga, para que otra lo retome. Sin Redis el lugar es de
/// la copia (ADR 0058): solo lo usa un trabajo que se puede repetir sin romper nada. Si el lugar se pierde mientras corre (la
/// renovación encontró la clave vencida o de otro), el trabajo se corta por su token: otra copia ya puede haberlo tomado
/// (KAN-678).
/// </summary>
internal sealed class ExclusiveCycle(IExclusiveSlots slots, string scope, ulong holderPrefix, TimeSpan period, TimeProvider clock)
{
    private long? _heldCycle;
    private IExclusiveSlot? _slot;

    /// <summary>Corre <paramref name="work"/> si esta copia toma el ciclo; false si otra lo tiene o esta ya lo corrió.</summary>
    internal Task<bool> TryRunAsync(Func<CancellationToken, Task> work, CancellationToken ct) =>
        TryRunAsync(async token =>
        {
            await work(token);
            return true;
        }, ct);

    /// <summary>
    /// Igual, para una vuelta que puede terminar sin lanzar y sin completarse (un lote que devolvió una falla): si
    /// <paramref name="work"/> devuelve false, suelta el ciclo como ante una excepción, y otra copia lo retoma en el mismo ciclo.
    /// </summary>
    internal async Task<bool> TryRunAsync(Func<CancellationToken, Task<bool>> work, CancellationToken ct)
    {
        if (!await TryAcquireAsync(ct)) return false;
        try
        {
            using var held = CancellationTokenSource.CreateLinkedTokenSource(ct, _slot!.LeaseLost);
            if (!await work(held.Token)) await ReleaseAsync();
            return true;
        }
        catch
        {
            await ReleaseAsync();
            throw;
        }
    }

    /// <summary>Suelta el ciclo que tiene esta copia, si tiene uno.</summary>
    internal async ValueTask ReleaseAsync()
    {
        var slot = Interlocked.Exchange(ref _slot, null);
        _heldCycle = null;
        if (slot is not null) await slot.DisposeAsync();
    }

    private async Task<bool> TryAcquireAsync(CancellationToken ct)
    {
        var cycle = clock.GetUtcNow().UtcTicks / period.Ticks;
        // Esta copia ya corrió este ciclo y lo sigue teniendo.
        if (_slot is not null && _heldCycle == cycle) return false;
        await ReleaseAsync();
        var slot = await slots.TryTakeAsync(scope, HolderId(cycle), ct);
        if (slot is null) return false;
        _heldCycle = cycle;
        _slot = slot;
        return true;
    }

    private Guid HolderId(long cycle)
    {
        Span<byte> bytes = stackalloc byte[16];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, holderPrefix);
        BinaryPrimitives.WriteInt64BigEndian(bytes[8..], cycle);
        return new Guid(bytes);
    }
}
