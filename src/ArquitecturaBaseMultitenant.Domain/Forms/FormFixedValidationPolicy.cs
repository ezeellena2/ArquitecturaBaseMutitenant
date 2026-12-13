using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Domain.ValueObjects.TaxIdValidators;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public enum FormFixedValidationStatus { Unread, Review, Valid }

/// <summary>Distingue un dato sin la forma esperada de uno legible que requiere revisión (277).</summary>
public static partial class FormFixedValidationPolicy
{
    private const string VirtualAccountPrefix = "000";

    public static FormFixedValidationStatus Evaluate(FormFixedValidation rule, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return FormFixedValidationStatus.Unread;
        var clean = value.Trim();
        return rule switch
        {
            FormFixedValidation.CbuCvu when IsAccountNumber(clean) => Status(AccountNumberIsValid(clean)),
            FormFixedValidation.CbuCvu when AliasShape().IsMatch(clean) => FormFixedValidationStatus.Valid,
            FormFixedValidation.TaxId when TaxIdShape().IsMatch(clean) => Status(ArgentineCuitValidator.IsValid(clean.Replace("-", "", StringComparison.Ordinal))),
            FormFixedValidation.Amount when AmountShape().IsMatch(clean) => Status(FormCatalogValueText.TryParseNumber(clean, false, out var number) && number > 0),
            FormFixedValidation.Date when DateShape().IsMatch(clean) => Status(FormCatalogValueText.TryParseDate(clean, out _)),
            _ => FormFixedValidationStatus.Unread,
        };
    }

    public static bool IsAccountNumber(string value) => value.Length == 22 && value.All(char.IsAsciiDigit);

    public static string? BankCode(string? account)
    {
        var value = account?.Trim();
        return value is not null && IsAccountNumber(value) && AccountNumberIsValid(value)
            && !value.StartsWith(VirtualAccountPrefix, StringComparison.Ordinal) ? value[..3] : null;
    }

    private static FormFixedValidationStatus Status(bool valid) => valid ? FormFixedValidationStatus.Valid : FormFixedValidationStatus.Review;

    private static bool AccountNumberIsValid(string account) =>
        (!account.StartsWith(VirtualAccountPrefix, StringComparison.Ordinal)
            || account.AsSpan(3, 4).IndexOfAnyExcept('0') >= 0 && account[8] == '0')
        && MatchesCheckDigit(account.AsSpan(0, 8)) && MatchesCheckDigit(account.AsSpan(8));

    // BCRA, Sistema Nacional de Pagos – Servicios de pago, §1.1 y §2.3: clave 10, ponderador 9713.
    private static bool MatchesCheckDigit(ReadOnlySpan<char> block)
    {
        ReadOnlySpan<int> weights = [3, 1, 7, 9];
        var sum = block[^1] - '0';
        for (var offset = 1; offset < block.Length; offset++)
            sum += (block[^(offset + 1)] - '0') * weights[(offset - 1) % weights.Length];
        return sum % 10 == 0;
    }

    [GeneratedRegex(@"\A(?=[a-zA-Z0-9.\-]{6,20}\z)[a-zA-Z0-9.\-]*[a-zA-Z][a-zA-Z0-9.\-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex AliasShape();

    [GeneratedRegex(@"\A(?:[0-9]{11}|[0-9]{2}-[0-9]{8}-[0-9])\z", RegexOptions.CultureInvariant)]
    private static partial Regex TaxIdShape();

    [GeneratedRegex(@"\A-?[0-9]+(?:\.[0-9]+)?\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex AmountShape();

    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex DateShape();
}
