namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormBankEntityReader
{
    Task<FormBankEntityRow?> FindAsync(string code, CancellationToken ct);
    Task<FormBankEntityRow?> FindUniqueNameAsync(string name, CancellationToken ct);
    /// <summary>Instantánea del catálogo acotado de prefijos de tres dígitos para validar un lote.</summary>
    Task<IReadOnlyList<FormBankEntityRow>> ListAsync(CancellationToken ct);
}

public sealed record FormBankEntityRow(string Code, string Name)
{
    public string? SearchName { get; init; }
}
