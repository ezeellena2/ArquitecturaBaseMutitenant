namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Los tipos de pregunta de un formulario (E14, §4).</summary>
public enum FormQuestionType
{
    ShortText,
    LongText,
    Number,
    Date,
    YesNo,
    Choice,
    MultiChoice,
    Photo,
    Document,
    Calculation,
    Rows,
    Location,
    Email,
}

/// <summary>Origen permitido de la foto que responde a una pregunta.</summary>
public enum FormPhotoSource
{
    CameraOrGallery,
    CameraOnly,
}
