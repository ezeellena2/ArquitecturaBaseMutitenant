using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using static ArquitecturaBaseMultitenant.Infrastructure.Identity.PersonalDataExportSource;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity;

/// <summary>Exporta las preferencias y datos de ingreso propios mediante proyecciones sin secretos, huellas ni datos administrativos.</summary>
internal sealed class AccountDataExportSource(ApplicationDbContext context, ITenantScope scope,
    IEnumerable<IExportOrganizationSource> organizations, ICultureCatalog cultures) : IAccountDataExportSource
{
    private readonly PersonalDataExportSource _personal = new(context, scope);

    public Task WriteAsync(Guid userId, Utf8JsonWriter writer, CancellationToken ct) =>
        _personal.WriteAsync(userId, writer, WriteSectionsAsync, ct);

    private async Task WriteSectionsAsync(Guid userId, Guid? personalId, Utf8JsonWriter writer, CancellationToken ct)
    {
        var account = await _personal.Db.Users.AsNoTracking().Where(user => user.Id == userId)
            .Select(user => new { user.DisplayName, user.FirstName, user.LastName, user.Culture, user.TimeZoneId }).SingleAsync(ct);
        writer.WriteStartObject("account");
        writer.WriteString("displayName", account.DisplayName);
        writer.WriteString("firstName", account.FirstName);
        writer.WriteString("lastName", account.LastName);
        writer.WriteString("culture", account.Culture);
        writer.WriteString("timeZoneId", account.TimeZoneId);
        await WriteContactsAsync(userId, writer, ct);
        await WriteLoginsAsync(userId, writer, ct);
        await WriteLegalAcceptancesAsync(userId, writer, ct);
        writer.WriteEndObject();

        var settings = personalId is null ? null : await _personal.Db.TenantSettings.AsNoTracking()
            .Where(row => row.TenantId == personalId)
            .Select(row => new { row.DefaultCulture, row.DefaultTimeZoneId, row.DefaultCurrency }).SingleOrDefaultAsync(ct);
        if (settings is null) writer.WriteNull("personal");
        else
        {
            writer.WriteStartObject("personal");
            writer.WriteString("defaultCulture", settings.DefaultCulture);
            writer.WriteString("defaultTimeZoneId", settings.DefaultTimeZoneId);
            writer.WriteString("defaultCurrency", settings.DefaultCurrency);
            writer.WriteEndObject();
        }

        var ids = _personal.Db.UserTenantAccesses.AsNoTracking().Where(access => access.UserId == userId).Select(access => access.TenantId);
        if (personalId is { } space)
            foreach (var source in organizations) ids = ids.Union(source.OrganizationIds(userId, space));

        var profile = await new CultureProfiles(cultures).LoadAsync(account.Culture, ct);
        var notice = FormattingTexts.Get("DataExportOrganizationNotice", profile);
        await WriteArrayAsync(writer, "organizations", after => _personal.Db.Tenants.AsNoTracking()
            .Where(row => row.Kind == TenantKind.Business && ids.Contains(row.Id)
                && (after == null || row.Id.CompareTo(after.Value) > 0))
            .OrderBy(row => row.Id).Take(BatchSize).Select(row => new { row.Id, row.Name }).ToArrayAsync(ct),
            row => row.Id, row =>
            {
                writer.WriteStartObject();
                writer.WriteString("name", row.Name);
                writer.WriteString("notice", notice);
                writer.WriteEndObject();
            }, ct);
    }

    private Task WriteContactsAsync(Guid userId, Utf8JsonWriter writer, CancellationToken ct) =>
        WriteArrayAsync(writer, "contacts", after => _personal.Db.LoginMethods.AsNoTracking()
            .Where(method => method.UserId == userId && (after == null || method.Id.CompareTo(after.Value) > 0))
            .OrderBy(method => method.Id).Take(BatchSize)
            .Select(method => new
            {
                method.Id,
                method.Type,
                method.IsPrimary,
                method.VerifiedAtUtc,
                method.ContactEmail,
                Value = method.Type == LoginMethodType.Google ? null : method.Value,
            }).ToArrayAsync(ct), row => row.Id, row =>
            {
                writer.WriteStartObject();
                writer.WriteString("type", row.Type.ToString());
                writer.WriteString("value", row.Value ?? row.ContactEmail?.Value);
                writer.WriteBoolean("isPrimary", row.IsPrimary);
                if (row.VerifiedAtUtc is { } verifiedAtUtc) writer.WriteString("verifiedAtUtc", verifiedAtUtc);
                else writer.WriteNull("verifiedAtUtc");
                writer.WriteEndObject();
            }, ct);

    private Task WriteLegalAcceptancesAsync(Guid userId, Utf8JsonWriter writer, CancellationToken ct) =>
        WriteArrayAsync(writer, "legalAcceptances", after =>
            (from accepted in _personal.Db.LegalAcceptances.AsNoTracking()
             join document in _personal.Db.LegalDocuments on accepted.LegalDocumentId equals document.Id
             where accepted.UserId == userId && (after == null || accepted.Id.CompareTo(after.Value) > 0)
             orderby accepted.Id
             select new { accepted.Id, document.Kind, accepted.Version, accepted.AcceptedAtUtc })
            .Take(BatchSize).ToArrayAsync(ct), row => row.Id, row =>
            {
                writer.WriteStartObject();
                writer.WriteString("kind", row.Kind.ToString());
                writer.WriteNumber("version", row.Version);
                writer.WriteString("acceptedAtUtc", row.AcceptedAtUtc);
                writer.WriteEndObject();
            }, ct);

    private sealed record LoginBatch : CursorRequest;

    private async Task WriteLoginsAsync(Guid userId, Utf8JsonWriter writer, CancellationToken ct)
    {
        var query = _personal.Db.LoginAudits.AsNoTracking().Where(row => row.UserId == userId)
            .Select(row => new { row.Id, row.Method, row.Succeeded, row.OccurredAtUtc });
        writer.WriteStartArray("logins");
        string? after = null;
        do
        {
            var page = await query.ToCursorResultAsync(new LoginBatch { Limit = BatchSize, After = after },
                row => row.OccurredAtUtc, row => row.Id, ct);
            foreach (var row in page.Items)
            {
                writer.WriteStartObject();
                writer.WriteString("method", row.Method.ToString());
                writer.WriteBoolean("succeeded", row.Succeeded);
                writer.WriteString("occurredAtUtc", row.OccurredAtUtc);
                writer.WriteEndObject();
            }
            await writer.FlushAsync(ct);
            after = page.NextCursor;
        } while (after is not null);
        writer.WriteEndArray();
    }
}
