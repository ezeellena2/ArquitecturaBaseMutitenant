using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;

namespace ArquitecturaBaseMultitenant.Application.Resources;

/// <summary>
/// Los nombres y las columnas de los datasets de reporte (ADR 0074, pilar 2): <c>Report.&lt;dataset&gt;@&lt;versión&gt;.Name</c> y
/// <c>.Column.&lt;key&gt;</c>. Los del núcleo están en «Reports»; los de un módulo, en los recursos del módulo, que nombra
/// <see cref="ReportDatasetDefinition.Texts"/>.
/// </summary>
public static class ReportTexts
{
    internal static ResourceManager ResourceManager { get; } =
        new("ArquitecturaBaseMultitenant.Application.Resources.Reports", typeof(ReportTexts).Assembly);

    /// <summary>
    /// El nombre del dataset en <paramref name="culture"/> (la de quien pide, o la del turno del Asistente, que corre fuera del pedido);
    /// su clave con versión si no tiene texto.
    /// </summary>
    public static string Name(ReportDatasetDefinition dataset, CultureInfo culture) => Find(dataset, "Name", culture) ?? dataset.Id;

    /// <summary>Explica cómo identificar las claves por recurso sin incluir el nombre ni valores de los recursos.</summary>
    public static string? DynamicFields(ReportDatasetDefinition dataset, CultureInfo culture) => Find(dataset, "DynamicFields", culture);

    /// <summary>Ejemplo en lenguaje natural para mostrar en «Qué podés pedirme».</summary>
    public static string? Example(ReportDatasetDefinition dataset, CultureInfo culture) => Find(dataset, "Example", culture);

    /// <summary>
    /// El nombre de un reporte: el del dataset y, si agrupa, por qué columnas («Chats de WhatsApp por Equipo y Esperando respuesta»).
    /// </summary>
    public static string Title(ReportDatasetDefinition dataset, IReadOnlyList<string> groupBy, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(groupBy);
        var name = Name(dataset, culture);
        if (groupBy.Count == 0) return name;
        var names = groupBy.Select(key => Find(dataset, "Column." + key, culture) ?? (dataset.DynamicFields is null ? key : null))
            .OfType<string>().Select(label => label.ToLower(culture)).ToArray();
        if (names.Length == 0) return name;
        var columns = string.Join(ResourceManager.GetString("Report.Title.And", culture) ?? " / ", names);
        // Sin string.Format: los textos no llevan números ni fechas, y el formato a mano solo va en DisplayFormatter.
        return (ResourceManager.GetString("Report.Title.By", culture) ?? "{0} ({1})")
            .Replace("{1}", columns, StringComparison.Ordinal)
            .Replace("{0}", name, StringComparison.Ordinal);
    }

    /// <summary>El nombre de una columna en <paramref name="culture"/>; su clave si no tiene texto.</summary>
    public static string Column(ReportDatasetDefinition dataset, string key, CultureInfo culture) => Find(dataset, "Column." + key, culture) ?? key;

    /// <summary>El texto de un valor de una columna enum (<c>.Value.&lt;columna&gt;.&lt;valor&gt;</c>); el valor tal cual si no tiene.</summary>
    public static string Value(ReportDatasetDefinition dataset, string key, string value, CultureInfo culture) =>
        Find(dataset, $"Value.{key}.{value}", culture) ?? value;

    private static string? Find(ReportDatasetDefinition dataset, string suffix, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        return dataset.Texts.GetString($"Report.{dataset.Id}.{suffix}", culture);
    }
}
