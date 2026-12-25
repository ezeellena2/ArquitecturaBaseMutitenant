using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity.OpenIddict;

/// <summary>
/// ADR 0062: la poda que trae OpenIddict, de a tramos de hasta un día de tokens. Sus stores de EF borran por condición sobre el
/// contexto scoped, así que cada tramo corre en la transacción del llamador: un apagado a mitad no deshace los tramos
/// anteriores. Borran de a mil filas por sentencia, pero todo lo que cae antes del umbral: por eso el umbral también se acota por
/// cantidad, y un día con muchos ingresos no es una sola transacción.
/// </summary>
internal sealed class OpenIddictPruner(
    ApplicationDbContext dbContext,
    IOpenIddictTokenManager tokens,
    IOpenIddictAuthorizationManager authorizations,
    IOptions<SessionLifetimeOptions> lifetimes) : IOpenIddictPruner
{
    /// <summary>Cuánto avanza el umbral como mucho en cada tramo, desde el token más viejo que queda por mirar.</summary>
    internal static readonly TimeSpan TrancheLength = TimeSpan.FromDays(1);

    /// <summary>
    /// Cuántos tokens entran en un tramo, y cuántas autorizaciones que ya no tenían ninguno. Las que se quedan sin tokens en el
    /// tramo se suman, y son a lo sumo tantas como ellos.
    /// </summary>
    internal const int TrancheRows = 5_000;

    public async Task<OpenIddictPruneTranche> PruneTrancheAsync(DateTime expiredBeforeUtc, DateTime? fromUtc,
        CancellationToken cancellationToken)
    {
        // OpenIddict poda por la fecha de creación lo que ya no sirve (vencido, revocado o canjeado). Corriendo el umbral lo
        // que dura el token más largo, el refresh token, todo lo que poda venció antes de expiredBeforeUtc: un refresh token
        // canjeado sigue hasta entonces y su reuso todavía revoca la cadena. Lo de vida corta queda un poco más; nunca menos.
        var finalThreshold = expiredBeforeUtc - TimeSpan.FromDays(lifetimes.Value.RefreshTokenDays);

        // El tramo va del token más viejo desde fromUtc a un día después, sin pasar el umbral final. El próximo sigue desde
        // ahí aunque este no haya podado ese token (uno que todavía sirve): así la corrida siempre avanza, y los días sin
        // tokens no cuestan un tramo.
        var tokenDates = Since(fromUtc, dbContext.Set<OpenIddictEntityFrameworkCoreToken<Guid>>().Select(token => token.CreationDate));
        var oldest = await tokenDates.Where(date => date < finalThreshold).MinAsync(cancellationToken);
        var threshold = oldest is { } start && start + TrancheLength < finalThreshold ? start + TrancheLength : finalThreshold;
        threshold = await LimitRowsAsync(tokenDates, threshold, cancellationToken);
        // Las autorizaciones que ya no tenían tokens van con el mismo umbral, y pueden ser muchas más que los tokens del tramo.
        threshold = await LimitRowsAsync(Since(fromUtc, dbContext.Set<OpenIddictEntityFrameworkCoreAuthorization<Guid>>()
            .Where(authorization => !authorization.Tokens.Any()).Select(authorization => authorization.CreationDate)), threshold, cancellationToken);
        var offset = new DateTimeOffset(DateTime.SpecifyKind(threshold, DateTimeKind.Utc), TimeSpan.Zero);

        var prunedTokens = await tokens.PruneAsync(offset, cancellationToken);

        // Después de los tokens: una autorización se poda cuando está revocada o ya no le queda ninguno. Su umbral es el
        // mismo, así que el primer tramo ya alcanza a las autorizaciones sin tokens más viejas que el token más viejo.
        var prunedAuthorizations = await authorizations.PruneAsync(offset, cancellationToken);

        return new OpenIddictPruneTranche(prunedTokens, prunedAuthorizations, threshold < finalThreshold ? threshold : null);
    }

    private static IQueryable<DateTime?> Since(DateTime? fromUtc, IQueryable<DateTime?> dates) =>
        fromUtc is { } from ? dates.Where(date => date >= from) : dates;

    /// <summary>
    /// El umbral, o el instante que sigue a la fila número <see cref="TrancheRows"/> si llega antes. Las creadas en ese mismo
    /// instante entran todas: así el tramo avanza aunque sean más que el tope.
    /// </summary>
    private static async Task<DateTime> LimitRowsAsync(IQueryable<DateTime?> dates, DateTime threshold, CancellationToken cancellationToken)
    {
        var last = await dates.Where(date => date < threshold).OrderBy(date => date).Skip(TrancheRows - 1)
            .FirstOrDefaultAsync(cancellationToken);
        // Un microsegundo: lo mínimo que distingue PostgreSQL.
        return last is { } date && date.AddMicroseconds(1) < threshold ? date.AddMicroseconds(1) : threshold;
    }
}
