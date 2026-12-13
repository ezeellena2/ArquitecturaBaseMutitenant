using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Common.Conversations;

/// <summary>La explicación redactada se admite sólo si describe la lectura con palabras genéricas y sin valores.</summary>
internal static class DocumentExplanationPolicy
{
    private static readonly HashSet<string> Vocabulary = new("""
        a al adjunto algun alguno algunos bastante banco bien cabecera campo campos cargo catalogo catalogos claro comprobante
        comprobar coincide como con conceptos corresponde cuenta datos de debito del deje dejados detalle detecte diferencia
        documento documentos dudoso dudosos el en encabezado encontre estan este estaban faltan faltante faltantes fecha
        fechas figura figuran firma formulario hay hora identifique ilegible ilegibles imagen importe importes incompleto incompletos
        informacion la las lei leyo legible legibles lectura leido leidos listo lo los mas medio moneda monto montos movimiento
        no nombre nombres numero numeros obligatorios observaciones operacion operaciones o para parte parcial pago pagos
        pendiente pendientes por prellenado prellenar principales propuse pude que quedo quedaron reconocido reconoci referencia
        referencias registre remito respuesta revise revisar se segun sin solo subtotal tipo total transferencia transferencias un una
        usados utiles validacion validaciones valor valores verificable y ya
        a about account amount amounts and are attachment bank been can could data date dates debit detected did document fields
        filled for form found from has have header i in incomplete is it left legible match matches missing no not number of
        on only operation partly payment pending prefilled read receipt recognized reference review some text the to total transfer
        type unreadable value values was were with
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

    internal static string? Clean(string? candidate)
    {
        var text = TextNormalizer.Clean(candidate);
        if (text is null || text.Length > ConversationAgentContractLimits.MaxReplyLength) return null;
        var folded = IdentifierNormalizer.FoldDiacritics(text);
        if (folded.Any(character => !char.IsAsciiLetter(character) && character is not (' ' or ',' or '.'))) return null;
        for (var index = 1; index < folded.Length; index++)
            if (folded[index - 1] is ',' or '.' && folded[index] != ' ') return null;
        var words = Words(folded);
        return words.Length > 0 && words.All(Vocabulary.Contains) ? text : null;
    }

    internal static string? FromExtraction(string? candidate, List<StructuredDocumentProposedValue> values)
    {
        if (Clean(candidate) is not { } text) return null;
        var words = Words(IdentifierNormalizer.FoldDiacritics(text)).ToHashSet(StringComparer.Ordinal);
        foreach (var value in values)
        {
            if (Words(IdentifierNormalizer.ToAsciiIdentifier(value.Value.Text ?? string.Empty, ' ')).Any(words.Contains)
                || Words(IdentifierNormalizer.ToAsciiIdentifier(value.BankName ?? string.Empty, ' ')).Any(words.Contains)) return null;
        }
        return text;
    }

    private static string[] Words(string text) => text.Split([' ', '.', ','], StringSplitOptions.RemoveEmptyEntries);
}
