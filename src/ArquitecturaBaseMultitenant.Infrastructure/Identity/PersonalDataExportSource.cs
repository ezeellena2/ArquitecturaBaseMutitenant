using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity;

/// <summary>
/// Única entrada técnica de las fuentes. Resuelve el espacio de la cuenta en el índice global antes de abrir
/// el alcance. Una persona que solo usó Empresa puede no tener espacio Personal. Nunca lo crea para exportar.
/// </summary>
internal sealed class PersonalDataExportSource(ApplicationDbContext db, ITenantScope scope)
{
    internal const int BatchSize = CursorRequest.MaxLimit;
    internal ApplicationDbContext Db => db;

    public async Task WriteAsync(Guid userId, Utf8JsonWriter writer,
        Func<Guid, Guid?, Utf8JsonWriter, CancellationToken, Task> writeSections, CancellationToken ct)
    {
        var owner = await db.Users.AsNoTracking()
            .Where(user => user.Id == userId && !user.IsPlatformOperator && user.Status == UserStatus.Active)
            .Select(user => new
            {
                PersonalId = (from access in db.UserTenantAccesses
                              join space in db.Tenants on access.TenantId equals space.Id
                              where access.UserId == user.Id && access.Status == MemberStatus.Active
                                  && space.Kind == TenantKind.Personal && space.Status == TenantStatus.Active
                              select (Guid?)space.Id).SingleOrDefault(),
            }).SingleOrDefaultAsync(ct);
        if (owner is null) throw new OperationCanceledException("The account is no longer active.", ct);
        using var personal = owner.PersonalId is { } id ? scope.Enter(id, TenantKind.Personal) : null;
        await writeSections(userId, owner.PersonalId, writer, ct);
        await writer.FlushAsync(ct);
    }

    // El cursor es interno. El identificador usado para avanzar no se publica en el archivo.
    internal static async Task WriteArrayAsync<T>(Utf8JsonWriter writer, string section, Func<Guid?, Task<T[]>> page,
        Func<T, Guid> id, Action<T> write, CancellationToken ct)
    {
        writer.WriteStartArray(section);
        Guid? after = null;
        while (true)
        {
            var rows = await page(after);
            foreach (var row in rows) write(row);
            if (rows.Length < BatchSize) break;
            await writer.FlushAsync(ct);
            after = id(rows[^1]);
        }
        writer.WriteEndArray();
    }
}
