using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormDocumentValuePolicyTests
{
    [Fact]
    public void A_negative_amount_remains_visible_for_correction()
    {
        var id = Guid.NewGuid();
        var field = new FormReadingField(id, "Importe", [FormFixedValidation.Amount], null);
        var checkedValue = FormDocumentValuePolicy.CheckValue(field, new StructuredCapturedValue(id, Number: -220.15m));

        Assert.Equal(FormFixedValidationStatus.Review, checkedValue.Status);
        Assert.Equal(-220.15m, checkedValue.Value!.Number);
    }

    [Fact]
    public void A_number_with_no_amount_shape_is_omitted()
    {
        var id = Guid.NewGuid();
        var field = new FormReadingField(id, "Importe", [FormFixedValidation.Amount], null);
        var checkedValue = FormDocumentValuePolicy.CheckValue(field, new StructuredCapturedValue(id, Text: "un montón"));

        Assert.Equal(FormFixedValidationStatus.Unread, checkedValue.Status);
        Assert.Null(checkedValue.Value);
    }

    [Fact]
    public async Task Text_without_a_verified_choice_requires_review()
    {
        var id = Guid.NewGuid();
        var model = new StructuredDocumentCandidate(Guid.NewGuid(), Guid.NewGuid(), "Comprobante", "Transferencia",
            [new(id, StructuredQuestionType.Choice, "Entidad", "Nombre del banco")]);
        var reading = new FormReading("Transferencia", false, [new(id, "Nombre del banco", [], null)], [], null);
        var candidate = new FormDocumentCandidate(model, reading, false, false);
        var policy = new FormDocumentValuePolicy(new FormBankEntityResolver(InterfaceStub.Of<IFormBankEntityReader>(new())));
        var values = await policy.CheckAsync(candidate, new([new(new(id, Text: "Banco de prueba"))]), TestContext.Current.CancellationToken);

        Assert.Equal(FormFixedValidationStatus.Review, Assert.Single(values).Status);

        var resolved = new StructuredChosenOption(Guid.NewGuid(), "Banco de prueba");
        var accepted = await policy.CheckAsync(candidate, new([new(new(id, Choices: [resolved]))]), TestContext.Current.CancellationToken);
        Assert.Equal(FormFixedValidationStatus.Valid, Assert.Single(accepted).Status);
    }
}
