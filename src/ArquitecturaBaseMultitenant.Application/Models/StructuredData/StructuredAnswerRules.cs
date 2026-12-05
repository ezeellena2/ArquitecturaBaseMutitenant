namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

/// <summary>
/// Lo que el canal que recibe una respuesta y quien la guarda por <c>IStructuredRecordSink</c> aplican igual (E14, §6.7): el largo por
/// defecto de los textos, los dígitos enteros de un número y el código con que se rechaza una respuesta que no coincide con su versión
/// o su oferta. Viven en el núcleo para que ningún módulo copie los del otro: si el canal dejara escribir más de lo que acepta el
/// guardado, la respuesta llegaría y se rechazaría.
/// </summary>
public static class StructuredAnswerRules
{
    public const int DefaultShortTextChars = 80;
    public const int DefaultLongTextChars = 600;
    public const int MaxNumberIntegerDigits = 15;

    /// <summary>El código que devuelve el guardado cuando la respuesta no coincide; el canal rechaza antes con el mismo.</summary>
    public const string InvalidResponseCode = "Forms.Record.InvalidResponse";
}
