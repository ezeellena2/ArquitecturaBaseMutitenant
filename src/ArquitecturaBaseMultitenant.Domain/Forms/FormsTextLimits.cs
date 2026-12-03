namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Los topes de texto de Formularios que <see cref="Common.TextLimits"/> no tiene (E12, §3); los comparten el dominio, los
/// validadores y los mapeos de EF, y la pantalla usa los mismos (269).
/// </summary>
public static class FormsTextLimits
{
    /// <summary>El texto de una opción, que es su título en WhatsApp; un nombre más largo se corta con <see cref="FormOptionTitle"/>.</summary>
    public const int OptionText = 30;
    /// <summary>El código de una opción, que no se ve en WhatsApp.</summary>
    public const int OptionCode = 40;
    /// <summary>El detalle de una opción, su descripción en WhatsApp.</summary>
    public const int OptionDetail = 300;
    /// <summary>La descripción de un catálogo.</summary>
    public const int CatalogDescription = 300;
    /// <summary>El nombre de un campo de las opciones (E13), un solo texto.</summary>
    public const int FieldName = 35;
    /// <summary>La clave de un campo, que nace del nombre y queda fija al guardar (E13).</summary>
    public const int FieldKey = 40;
    /// <summary>El largo máximo que admite la regla de un campo de texto, de 1 a este (E13).</summary>
    public const int FieldTextLength = 300;
    /// <summary>El nombre de un formulario (E14, §3).</summary>
    public const int FormName = 80;
    /// <summary>El prefijo de numeración de un formulario (<c>^[A-Z][A-Z0-9]{0,11}$</c>, E14, §3).</summary>
    public const int FormPrefix = 12;
    /// <summary>Un título de sección del formulario (E14, §14).</summary>
    public const int SectionTitle = 80;
    /// <summary>El texto del botón final en el borrador; el perfil de WhatsApp comprueba además su propio tope al publicar (E14, §14).</summary>
    public const int SubmitLabel = 80;
    /// <summary>La etiqueta de una pregunta en el borrador; el perfil de WhatsApp comprueba el tope de su control al publicar (E14, §14 y §16).</summary>
    public const int QuestionLabel = 200;
    /// <summary>La ayuda de una pregunta en el borrador; el perfil de WhatsApp comprueba el tope de su control al publicar (E14, §14).</summary>
    public const int QuestionHelp = 500;
    /// <summary>El texto de una opción propia en el borrador; el perfil de WhatsApp comprueba hasta 30 caracteres al publicar (E14, §14).</summary>
    public const int ChoiceLabel = 200;
}
