using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Ordena solo las declaraciones ya autorizadas. La pantalla y la pregunta son indicios, nunca permisos.
/// Las demás se pueden descubrir por el catálogo personal sin adivinar una clave interna.
/// </summary>
internal static class AssistantToolSelectionPolicy
{
    // Una primera oferta breve. El resto sigue disponible por búsqueda, incluso desde otra pantalla.
    private const int InitialReads = 6;

    internal static IReadOnlyList<AITool> Select(IReadOnlyList<AITool> offered, AssistantToolCatalog catalog,
        Access access, CultureInfo culture, AssistantMessageResponse question, AssistantMessageResponse? previous, bool continuing,
        IReadOnlyList<AssistantReportToolDataset>? datasets = null, AssistantMessageResponse? reply = null,
        IReadOnlySet<string>? actions = null)
    {
        var tokens = IdentifierNormalizer.ToAsciiIdentifier(question.Text, ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var words = Stems(tokens);
        var asksForReport = words.Overlaps(Reports) || GroupsByPeriod(tokens);
        var screen = question.Context?.Screen;
        var keys = offered.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
        var reads = catalog.All.Where(tool => keys.Contains(tool.Key)
            && tool.Key is not (AssistantCatalogReadSource.Catalog or HelpArticleReadSource.Help)).ToArray();
        var selected = new HashSet<string>(StringComparer.Ordinal) { AssistantCatalogReadSource.Catalog };
        if (NeedsHelp(screen, tokens, words)) selected.Add(HelpArticleReadSource.Help);
        var ranked = Rank(reads, words, screen, access, culture);
        if (previous is not null && ranked.Length == 0)
        {
            words.UnionWith(Words(previous.Text));
            ranked = Rank(reads, words, screen, access, culture);
        }
        selected.UnionWith(ranked);
        // Una lista con total ya resuelve el conteo. Sin lectura de la pantalla, solo cuentan sus datasets autorizados.
        var count = Counts.Overlaps(tokens) && screen is not null && datasets?.Any(row => row.Screen == screen) == true
            && !reads.Any(tool => tool.Capability.Screen?.ForAccess(access) == screen);
        if (count || asksForReport || ContinuesReport(reply, datasets))
            selected.Add(AssistantReportBuilder.ToolKey);
        if (Changes.Overlaps(tokens) || ContinuesProposal(reply, actions))
            selected.UnionWith(AssistantActionTools.Keys);
        if (continuing || question.Attachments.Count > 0 || words.Overlaps(Authoring))
            selected.Add(AssistantHomeAuthoringTool.Name);
        // Un turno de autoría dedicado conserva su contrato de herramientas sellado.
        return offered.Where(tool => selected.Contains(tool.Name) || AssistantAuthoringTools.Handles(tool.Name)).ToArray();
    }

    private static bool ContinuesReport(AssistantMessageResponse? reply, IReadOnlyList<AssistantReportToolDataset>? datasets) =>
        reply?.Report is { } report && datasets?.Any(row => row.Dataset == $"{report.Dataset}@{report.Version}") == true;

    private static bool ContinuesProposal(AssistantMessageResponse? reply, IReadOnlySet<string>? actions) =>
        reply?.Proposal is { Action: { } key, Version: { } version } && actions?.Contains($"{key}@{version}") == true;

    private static string[] Rank(AssistantCapabilityTool[] reads, HashSet<string> terms, string? screen, Access access, CultureInfo culture)
    {
        var candidates = reads.Select(tool => (tool.Key, Score: Score(tool, terms, screen, access, culture)))
            .Where(row => row.Score > 0).ToArray();
        // Una palabra suelta de un ejemplo no alcanza si la pregunta ya coincide con una descripción.
        var minimum = candidates.Any(row => row.Score > 1) ? 2 : 1;
        return candidates.Where(row => row.Score >= minimum).OrderByDescending(row => row.Score)
            .ThenBy(row => row.Key, StringComparer.Ordinal).Take(InitialReads).Select(row => row.Key).ToArray();
    }

    private static int Score(AssistantCapabilityTool tool, HashSet<string> words, string? screen, Access access, CultureInfo culture)
    {
        var target = tool.Capability.Screen?.ForAccess(access);
        // Una mención explícita de otra área pesa más que compartir la pantalla padre.
        // Por ejemplo, desde una ficha de formulario se puede preguntar por usuarios.
        var context = target is null ? 0 : screen == target ? 6
            : screen?.StartsWith(target + ".", StringComparison.Ordinal) == true ? 2 : 0;
        var other = CultureInfo.GetCultureInfo(culture.TwoLetterISOLanguageName == "es" ? "en" : "es");
        var subject = Words(tool.Subject(culture) + " " + tool.Subject(other));
        var keywords = Words(tool.Keywords(culture) + " " + tool.Keywords(other));
        var details = Words(tool.Description(culture) + " " + tool.Description(other));
        var examples = Words(tool.Example(culture) + " " + tool.Example(other));
        // Un término declarado para buscar (por ejemplo «falló») distingue mejor que el área común a muchas fichas.
        return context + 5 * keywords.Count(words.Contains) + 4 * subject.Count(words.Contains)
            + 3 * details.Count(words.Contains) + examples.Count(words.Contains);
    }

    // Plegar acentos y flexiones frecuentes también cuando se pregunta en el otro idioma.
    private static HashSet<string> Words(string value) => Stems(IdentifierNormalizer.ToAsciiIdentifier(value, ' ').Split(' '));

    private static HashSet<string> Stems(IEnumerable<string> tokens) => tokens.Where(word => word.Length >= 3 && !Skip.Contains(word))
        .Select(word => word.Length > 5 ? word[..5] : word).ToHashSet(StringComparer.Ordinal);

    private static readonly HashSet<string> Skip = new(
        "que del los las una unos con por para esta este estos estas ese esa hay mis sus tiene tengo tenemos puedo podes quien quienes cuando cuantos cuantas cuanto cuanta datos ayer hoy semana mes the and for can are you your this that how many which what does who when have has from data yesterday today week month".Split(' '),
        StringComparer.Ordinal);
    private static readonly HashSet<string> Counts = new("cuantos cuantas cantidad contar total many count number".Split(' '), StringComparer.Ordinal);
    private static bool NeedsHelp(string? screen, string[] tokens, HashSet<string> words) =>
        screen is not null || words.Count == 0 || Help.Overlaps(tokens) || string.Join(' ', tokens).Contains("por que ", StringComparison.Ordinal);

    private static readonly HashSet<string> Help = new(
        "ayuda guia como pasos explicar usar significa decir pasa corre ejecutar programar help guide how why steps explain meaning mean use instructions move run schedule".Split(' '),
        StringComparer.Ordinal);
    // «Altas por mes»: una cuenta por período la arma un reporte, no una lista.
    private static bool GroupsByPeriod(string[] tokens) => tokens.Zip(tokens.Skip(1)).Any(pair =>
        pair.First is "por" or "cada" or "per" or "by" or "each" && Periods.Contains(pair.Second));

    private static readonly HashSet<string> Periods = new("dia semana mes trimestre ano day week month quarter year".Split(' '), StringComparer.Ordinal);
    private static readonly HashSet<string> Reports = Words("reporte informe grafico tabla agrupa agrupar agrupado tendencia comparar exportar desglose report chart table group breakdown trends compare export");
    private static readonly HashSet<string> Changes = new(
        ("accion acciones crear crea creame editar edita cambiar cambia modificar modifica agregar agrega invitar invita invitas asignar asigna borrar borra " +
        "eliminar elimina quitar quita activar activa desactivar desactiva enviar envia guardar guarda actualizar actualiza publicar publica duplicar duplica renombrar renombra " +
        "action create edit change add invite assign delete remove activate deactivate send save update publish duplicate rename").Split(' '), StringComparer.Ordinal);
    private static readonly HashSet<string> Authoring = Words("formulario catalogo excel planilla importar form catalog spreadsheet import");

    internal static IEnumerable<string> Discovered(AssistantCapabilityItem item) =>
        !item.Channels.Any(channel => channel.Channel == "assistant" && channel.On) ? [] : item.Kind switch
        {
            "read" => [item.Key],
            "explain" => [HelpArticleReadSource.Help],
            "report" => [AssistantReportBuilder.ToolKey],
            "action" => AssistantActionTools.Keys,
            _ => [],
        };
}
