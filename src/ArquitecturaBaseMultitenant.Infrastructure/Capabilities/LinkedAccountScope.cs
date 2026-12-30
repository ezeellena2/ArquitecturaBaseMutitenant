using System.Data;
using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Capabilities;

/// <summary>
/// El consumidor aporta la organización y el vínculo verificado. La fábrica relee la cuenta y la membresía
/// antes de resolver al escritor. Nunca se reutilizan la conexión ni el actor del consumidor.
/// </summary>
internal sealed class LinkedAccountScope(IServiceScopeFactory scopes, ITenantContext tenant, ICurrentUser user,
    IExecutionActorContext actors, ApplicationDbContext db) : ILinkedAccountScope
{
    public async Task<Result<TResult>> RunForLinkedAccountAsync<TService, TResult>(Guid linkedAccountId,
        Func<TService, CancellationToken, Task<Result<TResult>>> work, CancellationToken ct) where TService : notnull
    {
        ArgumentNullException.ThrowIfNull(work);
        ct.ThrowIfCancellationRequested();
        if (actors.Actor is not null || user.UserId is not null || user.Access is not null || user.IntegrationCredentialId is not null)
            throw new InvalidOperationException("A linked account cannot replace the current identity.");
        if (db.Database.CurrentTransaction is not null || db.Database.GetDbConnection().State != ConnectionState.Closed)
            throw new InvalidOperationException("The consumer must release its transaction and connection before entering a linked account.");
        if (linkedAccountId == Guid.Empty || tenant.TenantId is not { } tenantId || tenant.TenantKind == TenantKind.Personal)
            return AccessErrors.Wrong;

        // El alcance técnico del consumidor puede no indicar la clase. Solo la membresía real de Empresa es válida.
        var candidate = new ExecutionActor(linkedAccountId, Access.Business, tenantId, string.Empty, string.Empty)
        {
            TenantKind = TenantKind.Business,
            Channel = CapabilityChannel.WhatsApp,
        };
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var actor = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(candidate, ct);
        if (actor.IsFailure) return actor.Error;

        ct.ThrowIfCancellationRequested();
        using var entered = services.GetRequiredService<IExecutionActorScope>().Enter(actor.Value);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(actor.Value.Culture);
        return await work(services.GetRequiredService<TService>(), ct);
    }
}
