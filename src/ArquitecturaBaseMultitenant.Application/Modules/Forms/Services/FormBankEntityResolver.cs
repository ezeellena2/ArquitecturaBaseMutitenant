using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>El código de una CBU verificada prevalece. Si falta, el nombre del documento debe identificar un único banco (O45).</summary>
internal sealed class FormBankEntityResolver(IFormBankEntityReader banks)
{
    internal Task<IReadOnlyList<FormBankEntityRow>> LoadAsync(CancellationToken ct) => banks.ListAsync(ct);

    public Task<(FormFixedValidationStatus Status, FormBankEntityRow? Entity)> ResolveAsync(string? account, string? bankName, CancellationToken ct) =>
        ResolveAsync(account, bankName, null, ct);

    internal async Task<(FormFixedValidationStatus Status, FormBankEntityRow? Entity)> ResolveAsync(string? account, string? bankName,
        IReadOnlyList<FormBankEntityRow>? snapshot, CancellationToken ct)
    {
        var clean = account?.Trim();
        if (clean is not null && FormFixedValidationPolicy.IsAccountNumber(clean))
        {
            var code = FormFixedValidationPolicy.BankCode(clean);
            if (code is not null) return Resolve(snapshot is null ? await banks.FindAsync(code, ct) : snapshot.SingleOrDefault(row => row.Code == code));
            if (FormFixedValidationPolicy.Evaluate(FormFixedValidation.CbuCvu, clean) == FormFixedValidationStatus.Review)
                return (FormFixedValidationStatus.Review, null);
        }

        return string.IsNullOrWhiteSpace(bankName) ? (FormFixedValidationStatus.Unread, null)
            : Resolve(snapshot is null ? await banks.FindUniqueNameAsync(bankName, ct) : FindInSnapshot(snapshot, bankName));
    }

    private static FormBankEntityRow? FindInSnapshot(IReadOnlyList<FormBankEntityRow> snapshot, string name)
    {
        if (name.Length > FormBankEntity.MaxNameLength) return null;
        var key = FormBankEntity.SearchKey(name);
        var words = key.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return null;
        var matches = snapshot.Where(bank => words.All(word => bank.SearchName?.Contains(" " + word + " ", StringComparison.Ordinal) == true))
            .OrderByDescending(bank => bank.SearchName == key).Take(2).ToArray();
        if (matches.Length == 1 || matches.Length == 2 && matches[0].SearchName == key && matches[1].SearchName != key) return matches[0];
        return null;
    }

    private static (FormFixedValidationStatus, FormBankEntityRow?) Resolve(FormBankEntityRow? bank) =>
        (bank is null ? FormFixedValidationStatus.Review : FormFixedValidationStatus.Valid, bank);
}
