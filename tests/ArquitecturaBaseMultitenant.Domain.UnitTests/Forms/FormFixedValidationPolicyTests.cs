using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormFixedValidationPolicyTests
{
    [Theory]
    [InlineData(FormFixedValidation.CbuCvu, "0111234800123456789016", FormFixedValidationStatus.Valid)]
    [InlineData(FormFixedValidation.CbuCvu, "0000006200000000022220", FormFixedValidationStatus.Valid)]
    [InlineData(FormFixedValidation.CbuCvu, "0000006210000000022227", FormFixedValidationStatus.Review)]
    [InlineData(FormFixedValidation.CbuCvu, "0111234700123456789016", FormFixedValidationStatus.Review)]
    [InlineData(FormFixedValidation.CbuCvu, "0111234800123456789015", FormFixedValidationStatus.Review)]
    [InlineData(FormFixedValidation.CbuCvu, "0000000000000000000000", FormFixedValidationStatus.Review)]
    [InlineData(FormFixedValidation.CbuCvu, "011-123456/7", FormFixedValidationStatus.Unread)]
    [InlineData(FormFixedValidation.CbuCvu, "123456789012", FormFixedValidationStatus.Unread)]
    [InlineData(FormFixedValidation.CbuCvu, "mi.alias-publico", FormFixedValidationStatus.Valid)]
    [InlineData(FormFixedValidation.CbuCvu, "..---..", FormFixedValidationStatus.Unread)]
    [InlineData(FormFixedValidation.TaxId, "20-12345678-6", FormFixedValidationStatus.Valid)]
    [InlineData(FormFixedValidation.TaxId, "20-12345678-0", FormFixedValidationStatus.Review)]
    [InlineData(FormFixedValidation.TaxId, "201234567", FormFixedValidationStatus.Unread)]
    [InlineData(FormFixedValidation.TaxId, "A20123456780", FormFixedValidationStatus.Unread)]
    [InlineData(FormFixedValidation.Amount, "-250.25", FormFixedValidationStatus.Review)]
    [InlineData(FormFixedValidation.Amount, "0", FormFixedValidationStatus.Review)]
    [InlineData(FormFixedValidation.Amount, "250.25", FormFixedValidationStatus.Valid)]
    [InlineData(FormFixedValidation.Amount, "1234567890123456789012345678901234567890", FormFixedValidationStatus.Review)]
    [InlineData(FormFixedValidation.Amount, "desconocido", FormFixedValidationStatus.Unread)]
    [InlineData(FormFixedValidation.Date, "2024-02-29", FormFixedValidationStatus.Valid)]
    [InlineData(FormFixedValidation.Date, "2026-02-29", FormFixedValidationStatus.Review)]
    [InlineData(FormFixedValidation.Date, "desconocida", FormFixedValidationStatus.Unread)]
    public void Keeps_dimensions_separate(FormFixedValidation rule, string value, FormFixedValidationStatus expected) =>
        Assert.Equal(expected, FormFixedValidationPolicy.Evaluate(rule, value));

    [Theory]
    [InlineData("0111234800123456789016", "011")]
    [InlineData("0000006200000000022220", null)]
    [InlineData("0111234700123456789016", null)]
    [InlineData("mi.alias-publico", null)]
    public void Only_a_valid_cbu_supplies_a_bank_code(string account, string? expected) =>
        Assert.Equal(expected, FormFixedValidationPolicy.BankCode(account));
}
