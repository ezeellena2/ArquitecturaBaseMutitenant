using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant.Evaluation;

public sealed class FormDocumentEvaluationTests
{
    [Theory]
    [InlineData("Banco del Ejemplo", "-125.75")]
    [InlineData("Billetera del Ejemplo", "125.75")]
    public async Task Simulated_read_preserves_the_bank_from_the_logo_and_the_signed_amount_in_the_second_pass(
        string bank, string expectedAmount)
    {
        var definitionId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var bankFieldId = Guid.NewGuid();
        var amountFieldId = Guid.NewGuid();
        var amount = decimal.Parse(expectedAmount, CultureInfo.InvariantCulture);
        using var image = new MemoryStream([1, 2, 3]);
        var input = new StructuredDocumentInput(new StructuredDocumentBinary(FileMediaTypes.Png, image),
        [
            new(definitionId, versionId, "Comprobante", "Comprobante bancario",
            [new(bankFieldId, StructuredQuestionType.ShortText, "Banco", "Nombre del banco"),
                new(amountFieldId, StructuredQuestionType.Number, "Importe", "Monto con su signo")]),
        ]);
        var ct = TestContext.Current.CancellationToken;

        var first = await AssistantDocumentPromptBuilder.BuildAsync(input, classify: true, ct);

        Assert.NotNull(first);
        Assert.Contains("logo", first[0].Text, StringComparison.Ordinal);
        Assert.Contains("signo", first[0].Text, StringComparison.Ordinal);
        Assert.Single(first[1].Contents.OfType<DataContent>());
        var firstResult = AssistantDocumentResultPolicy.Classification(JsonSerializer.Serialize(new
        {
            definitionIds = new[] { definitionId },
            readText = FormattableString.Invariant($"Banco por logo: {bank}. Importe: {amount}."),
        }), input);
        Assert.NotNull(firstResult);
        Assert.Equal(definitionId, Assert.Single(firstResult.DefinitionIds));

        var followUp = input with { Content = new StructuredDocumentText(firstResult.ReadText) };
        var second = await AssistantDocumentPromptBuilder.BuildAsync(followUp, classify: false, ct);

        Assert.NotNull(second);
        Assert.Contains(bank, second[1].Text, StringComparison.Ordinal);
        Assert.Empty(second[1].Contents.OfType<DataContent>());
        var extracted = AssistantDocumentResultPolicy.Extraction(JsonSerializer.Serialize(new
        {
            values = new object[] { new { fieldId = bankFieldId, bankName = bank }, new { fieldId = amountFieldId, number = amount } },
        }), followUp);
        Assert.NotNull(extracted);
        Assert.Collection(extracted.Values, item => Assert.Equal(bank, item.BankName), item => Assert.Equal(amount, item.Value.Number));
    }
}
