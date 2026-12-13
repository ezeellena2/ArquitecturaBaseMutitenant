using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

internal sealed class FormBankEntitySeed(ApplicationDbContext context) : IModuleDataSeedContributor
{
    internal const string Resource = "FormsReferenceData.bcra-entidades-2026-12-12.json";

    public async Task StageAsync(CancellationToken ct)
    {
        context.RequireTransaction();
        var existing = await context.Set<FormBankEntity>().Select(bank => bank.Code).ToListAsync(ct);
        var codes = existing.ToHashSet(StringComparer.Ordinal);
        foreach (var bank in Load())
            if (codes.Add(bank.Code)) context.Add(bank);
    }

    internal static IReadOnlyList<FormBankEntity> Load()
    {
        using var stream = typeof(FormBankEntitySeed).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException("The BCRA bank entities are missing.");
        using var data = JsonDocument.Parse(stream);
        return [.. data.RootElement.GetProperty("entities").EnumerateArray().Select(row =>
            FormBankEntity.Create(row.GetProperty("code").GetString()!, row.GetProperty("name").GetString()!))];
    }
}
