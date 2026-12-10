using ArquitecturaBaseMultitenant.Domain.Common;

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
    public const int MaxItemsPerFlow = 10;
    public const int MaxFilesPerResponse = StructuredRecordFileLimits.Count;
    public const long MaxFileBytesPerResponse = StructuredRecordFileLimits.ByteLength;
    public const string RecordFileUse = "forms:record";

    public static IReadOnlyList<string> PhotoMediaTypes => FileMediaTypes.Images;

    public static IReadOnlyList<string> DocumentMediaTypes { get; } = Array.AsReadOnly(new[]
    {
        FileMediaTypes.Pdf, FileMediaTypes.Word, FileMediaTypes.WordOpenXml, FileMediaTypes.Excel,
        FileMediaTypes.ExcelOpenXml, FileMediaTypes.Jpeg, FileMediaTypes.Png,
    });

    public static bool IsFileType(StructuredQuestionType type) => type is StructuredQuestionType.Photo or StructuredQuestionType.Document;

    public static bool AreValidFileCounts(int? min, int? max, bool required) =>
        min is >= 0 && max is >= 1 and <= MaxFilesPerResponse && min <= max && required == (min > 0);

    /// <summary>El código que devuelve el guardado cuando la respuesta no coincide; el canal rechaza antes con el mismo.</summary>
    public const string InvalidResponseCode = "Forms.Record.InvalidResponse";
    public const string RowsInvalidCode = "Forms.Record.RowsInvalid";
    public const string FileRejectedCode = "Forms.Record.FileRejected";
    public const string FileDownloadFailedCode = "Forms.Record.FileDownloadFailed";
}
