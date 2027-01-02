using System.Text.RegularExpressions;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Quita del texto libre los correos y las secuencias largas de dígitos. No hacen falta para ordenar el pedido.</summary>
internal static partial class HelpdeskClassificationTextPolicy
{
    private const string Hidden = "[…]";

    internal static string Minimize(string text) => LongNumber().Replace(Address().Replace(text, Hidden), Hidden);

    [GeneratedRegex(@"[^\s@<>()\[\],;:]{1,64}@[^\s@<>()\[\],;:]{1,255}", RegexOptions.CultureInvariant)]
    private static partial Regex Address();

    // Teléfonos, documentos, tarjetas y cuentas, con los separadores habituales.
    [GeneratedRegex(@"\+?\d(?:[ .()/-]{0,2}\d){6,}", RegexOptions.CultureInvariant)]
    private static partial Regex LongNumber();
}
