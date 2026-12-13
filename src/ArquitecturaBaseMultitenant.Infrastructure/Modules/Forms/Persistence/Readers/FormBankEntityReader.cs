using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormBankEntityReader(ApplicationDbContext context) : IFormBankEntityReader
{
    public async Task<IReadOnlyList<FormBankEntityRow>> ListAsync(CancellationToken ct) => await context.Set<FormBankEntity>().AsNoTracking()
        .OrderBy(bank => bank.Code).Select(bank => new FormBankEntityRow(bank.Code, bank.Name) { SearchName = bank.SearchName }).ToArrayAsync(ct);

    public Task<FormBankEntityRow?> FindAsync(string code, CancellationToken ct) => context.Set<FormBankEntity>().AsNoTracking()
        .Where(bank => bank.Code == code).Select(bank => new FormBankEntityRow(bank.Code, bank.Name)).SingleOrDefaultAsync(ct);

    public async Task<FormBankEntityRow?> FindUniqueNameAsync(string name, CancellationToken ct)
    {
        if (name.Length > FormBankEntity.MaxNameLength) return null;
        var key = FormBankEntity.SearchKey(name);
        var words = key.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return null;
        var query = context.Set<FormBankEntity>().AsNoTracking();
        foreach (var word in words)
        {
            var term = " " + word + " ";
            query = query.Where(bank => bank.SearchName.Contains(term));
        }
        // El catálogo admite hasta 999 claves. Dos filas bastan para comprobar si hay una coincidencia única.
        var matches = await query.OrderByDescending(bank => bank.SearchName == key).ThenBy(bank => bank.Code).Take(2)
            .Select(bank => new { Row = new FormBankEntityRow(bank.Code, bank.Name), Exact = bank.SearchName == key }).ToListAsync(ct);
        if (matches.Count == 1 || matches.Count == 2 && matches[0].Exact && !matches[1].Exact) return matches[0].Row;
        return null;
    }
}
