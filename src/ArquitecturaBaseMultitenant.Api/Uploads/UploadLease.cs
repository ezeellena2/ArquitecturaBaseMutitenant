using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Api.Uploads;

/// <summary>Combina el lugar distribuido de una persona y el lugar local de esta copia.</summary>
internal sealed class UploadLease(IExclusiveSlot person, IDisposable copy, Error busy) : IAsyncDisposable
{
    internal bool IsLost => person.IsLeaseLost;
    internal CancellationToken LeaseLost => person.LeaseLost;
    internal Error Busy => busy;

    internal static async Task<Result<IAsyncDisposable>> TryTakeAsync(IServiceProvider services, string scope, UploadQueue queue,
        Error busy, Error queueFull, CancellationToken ct)
    {
        var personId = services.GetRequiredService<ICurrentUser>().UserId
            ?? throw new InvalidOperationException("An upload slot needs the person of the request.");
        var person = await services.GetRequiredService<IExclusiveSlots>().TryTakeAsync(scope, personId, ct);
        if (person is null) return busy;

        IDisposable? copy = null;
        try
        {
            var tenant = services.GetRequiredService<ITenantContext>();
            var organizationId = tenant.TenantKind == TenantKind.Business ? tenant.RequiredTenantId : Guid.Empty;
            copy = await queue.TryAcquireAsync(organizationId, ct);
            return copy is null ? queueFull : Result.Success<IAsyncDisposable>(new UploadLease(person, copy, busy));
        }
        finally
        {
            if (copy is null) await person.DisposeAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            copy.Dispose();
        }
        finally
        {
            await person.DisposeAsync();
        }
    }
}
