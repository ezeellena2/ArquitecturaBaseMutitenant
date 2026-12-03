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
}
