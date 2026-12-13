using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Entidad financiera de la nómina pública del BCRA. Su clave es el prefijo de tres posiciones de una CBU.</summary>
public sealed class FormBankEntity
{
    public const int CodeLength = 3;
    public const int MaxNameLength = 200;
    public const int MaxSearchNameLength = MaxNameLength + 2;

    private FormBankEntity() { }

    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string SearchName { get; private set; } = null!;

    public static FormBankEntity Create(string code, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (code.Length != CodeLength || !code.All(char.IsAsciiDigit) || code == "000")
            throw new ArgumentException("The bank code must be a three-digit CBU prefix.", nameof(code));
        var clean = name.Trim();
        if (clean.Length > MaxNameLength) throw new ArgumentException("The bank name is too long.", nameof(name));
        return new FormBankEntity { Code = code, Name = clean, SearchName = SearchKey(clean) };
    }

    public static string SearchKey(string name) => " " + IdentifierNormalizer.ToAsciiIdentifier(name, ' ') + " ";
}
