using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormAuthoringBuilderTests
{
    [Fact]
    public async Task A_location_is_rejected_at_the_argument_path_before_looking_up_a_target()
    {
        var builder = new FormAuthoringBuilder(new AcceptShape(), null!, null!, null!, null!);
        using var document = JsonDocument.Parse("""
            {"name":"Visita","audience":"customers","questions":[{"type":"location","label":"Dónde","required":true}]}
            """);
        var result = await builder.BuildFormAsync(new StructuredAuthoringRequest(StructuredAuthoringKind.Form, document.RootElement),
            TestContext.Current.CancellationToken);

        var validation = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(new[] { FormProposalErrors.InvalidCode }, validation.Errors["questions.0.type"]);
    }

    [Fact]
    public async Task A_bad_enum_is_rejected_at_its_path_before_proposing()
    {
        var builder = new FormAuthoringBuilder(new AcceptShape(), null!, null!, null!, null!);
        using var document = JsonDocument.Parse("""{"name":"Visita","audience":"everyone","questions":[]}""");
        var result = await builder.BuildFormAsync(new StructuredAuthoringRequest(StructuredAuthoringKind.Form, document.RootElement),
            TestContext.Current.CancellationToken);

        var validation = Assert.IsType<ValidationError>(result.Error);
        Assert.Contains("audience", validation.Errors.Keys);
    }

    [Theory]
    [InlineData("ped-26", "PED26")]
    [InlineData("péd 26", "PED26")]
    [InlineData("26-ped", "P26PED")]
    public void Prefix_correction_keeps_significant_letters_and_digits(string requested, string expected) =>
        Assert.Equal(expected, FormAuthoringBuilder.NormalizePrefix(requested, "Pedidos"));

    [Theory]
    [InlineData("text", 1, true)]
    [InlineData("text", 2, true)]
    [InlineData("text", 0, false)]
    [InlineData("text", 3, false)]
    [InlineData("missing-field", 1, false)]
    public void A_spreadsheet_mapping_can_share_the_code_column_but_only_uses_existing_columns(string field, int column, bool expected)
    {
        var mapping = new Dictionary<string, int> { ["code"] = 1, ["text"] = 1, [field] = column };
        Assert.Equal(expected, FormCatalogFileResolver.IsValidMapping(mapping, 2, FormCatalogValueType.Text, []));
    }

    private sealed class AcceptShape : IRequestValidator
    {
        public Task<ValidationError?> ValidateAsync<TRequest>(TRequest request, CancellationToken cancellationToken) =>
            Task.FromResult<ValidationError?>(null);
    }
}
