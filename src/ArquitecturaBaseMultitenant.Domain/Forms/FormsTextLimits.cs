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
    /// <summary>El SHA-256 en hexadecimal del JSON canónico de una versión sellada (E14, §3).</summary>
    public const int ContentHash = 64;
    /// <summary>El nombre del Flow en Meta, hasta 80 caracteres en NFC (E14, §3 y §14).</summary>
    public const int FlowName = 80;
    /// <summary>El código de error persistido en una publicación fallida o incierta (E14, §3).</summary>
    public const int PublicationErrorCode = 120;
    /// <summary>La clave de idempotencia del origen de una respuesta (<c>whatsapp:&lt;sessionId&gt;</c>, E14, §3).</summary>
    public const int RecordSourceKey = 200;
    /// <summary>El texto de una respuesta de formulario (E14, §3).</summary>
    public const int RecordTextValue = 10_000;
    /// <summary>El valor canónico sellado de una opción de catálogo tipado en una respuesta (E14, §3).</summary>
    public const int ChoiceValue = 60;
    /// <summary>La búsqueda en textos largos o adentro de una faceta de respuestas (E15, §Contrato).</summary>
    public const int RecordSearch = 100;
    /// <summary>El nombre de un dato de las personas (E16).</summary>
    public const int PersonDataName = 80;
    /// <summary>La clave de un dato de las personas (<c>^[a-z][a-z0-9_]{0,39}$</c>), que nace del nombre y queda fija al guardar (E16, 130).</summary>
    public const int PersonDataKey = 40;
    /// <summary>El valor de un dato de texto de una persona (E16).</summary>
    public const int PersonDataText = 300;
    /// <summary>El nombre de una carpeta de formularios y catálogos (E26).</summary>
    public const int FolderName = 80;
    /// <summary>La clave estable de una carpeta del sistema (E26).</summary>
    public const int FolderSystemKey = 64;
    /// <summary>El largo máximo del emoji de una carpeta (E26, IW1-B).</summary>
    public const int FolderIcon = FormIcon.MaxLength;
}
