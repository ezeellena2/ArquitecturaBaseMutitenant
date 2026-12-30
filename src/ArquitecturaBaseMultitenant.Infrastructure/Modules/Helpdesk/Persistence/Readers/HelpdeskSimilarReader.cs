using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Busca por comienzos de palabra en los títulos y descripciones visibles de la organización.</summary>
internal sealed partial class HelpdeskSimilarReader(ApplicationDbContext context, ITenantContext tenant) : IHelpdeskSimilarReader
{
    public async Task<IReadOnlyList<HelpdeskSimilarItem>> ListAsync(string title, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        // Los operadores los aporta el lector. Del título entran solo letras y dígitos, en un parámetro.
        var words = Terms().Matches(IdentifierNormalizer.FoldDiacritics(title))
            .Select(match => match.Value).Distinct(StringComparer.Ordinal).Take(8);
        var prefixes = string.Join(" | ", words.Select(word => word + ":*"));
        if (prefixes.Length == 0) return [];

        return await context.Set<HelpdeskRequest>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.Visibility == HelpdeskVisibility.Shared
                && (row.Status == HelpdeskRequestStatus.Received || row.Status == HelpdeskRequestStatus.InProgress)
                && (row.Origin == HelpdeskRequestOrigin.Web || row.Origin == HelpdeskRequestOrigin.Assistant
                    || row.Origin == HelpdeskRequestOrigin.WhatsApp))
            .Select(row => new
            {
                row.Id,
                row.JiraKey,
                row.Title,
                row.Status,
                row.CreatedAtUtc,
                // EF traduce ToLower a lower en PostgreSQL, igual que el índice de expresión.
#pragma warning disable CA1304, CA1311
                Vector = EF.Functions.ToTsVector("simple", SearchFunctions.Unaccent((row.Title + " " + row.Description).ToLower())),
#pragma warning restore CA1304, CA1311
                Query = EF.Functions.ToTsQuery("simple", SearchFunctions.Unaccent(prefixes)),
            })
            .Where(row => row.Vector.Matches(row.Query))
            .OrderByDescending(row => row.Vector.Rank(row.Query))
            .ThenByDescending(row => row.CreatedAtUtc)
            .ThenByDescending(row => row.Id)
            .Take(HelpdeskSimilarResponse.MaxItems)
            .Select(row => new HelpdeskSimilarItem(row.Id, row.JiraKey, row.Title, row.Status))
            .ToListAsync(ct);
    }

    [GeneratedRegex(@"[\p{L}\p{Nd}]{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex Terms();
}
