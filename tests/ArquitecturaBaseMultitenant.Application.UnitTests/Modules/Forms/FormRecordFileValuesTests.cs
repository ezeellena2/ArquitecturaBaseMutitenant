using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormRecordFileValuesTests
{
    [Fact]
    public void A_file_question_is_handled_by_the_file_writer_and_emits_no_scalar_rows()
    {
        var question = new FormDraftQuestion(Guid.NewGuid(), FormQuestionType.Photo, "Entrada", null,
            true, null, null, null, null, null, null, [], PhotoSource: FormPhotoSource.CameraOrGallery,
            MinFiles: 1, MaxFiles: 2);

        var prepared = FormRecordValuesBuilder.Prepare([question], [], FormRecordCatalogContext.Empty);

        Assert.True(prepared.IsSuccess, prepared.IsFailure ? prepared.Error.Code : null);
        Assert.Empty(prepared.Value.ValueFactories);
    }

    [Fact]
    public void A_scalar_value_for_a_file_question_is_rejected()
    {
        var fieldId = Guid.NewGuid();
        var question = new FormDraftQuestion(fieldId, FormQuestionType.Document, "Factura", null,
            true, null, null, null, null, null, null, [], MinFiles: 1, MaxFiles: 2);
        var values = new Dictionary<Guid, StructuredCapturedValue> { [fieldId] = new(fieldId, Text: "factura.pdf") };

        var prepared = FormRecordValuesBuilder.Prepare([question], values, FormRecordCatalogContext.Empty);

        Assert.True(prepared.IsFailure);
    }
}
