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

    /// <summary>El nombre del dataset en la cultura de quien pide; su clave con versión si no tiene texto.</summary>
    public static string Name(ReportDatasetDefinition dataset) => Find(dataset, "Name") ?? dataset.Id;

    /// <summary>El nombre de una columna en la cultura de quien pide; su clave si no tiene texto.</summary>
    public static string Column(ReportDatasetDefinition dataset, string key) => Find(dataset, "Column." + key) ?? key;

    private static string? Find(ReportDatasetDefinition dataset, string suffix) =>
        dataset.Texts.GetString($"Report.{dataset.Id}.{suffix}", CultureInfo.CurrentUICulture);
}
