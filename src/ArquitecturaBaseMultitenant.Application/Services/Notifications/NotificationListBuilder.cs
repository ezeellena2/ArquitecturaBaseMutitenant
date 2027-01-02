using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>Arma la campana de una persona sin perder las otras áreas si una falla.</summary>
internal sealed partial class NotificationListBuilder(IEnumerable<INotificationSource> sources, IReadSavepoint isolation)
{
    /// <summary>Los avisos de todas las fuentes, hasta 50: primero Atención y después Novedades, cada grupo del más nuevo al más viejo.</summary>
    internal async Task<(NotificationItem[] Items, string[] Missing)> ListAsync(NotificationContext context, ILogger logger,
        CancellationToken cancellationToken)
    {
        var missing = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<NotificationItem>();
        // Cada fuente lee con el mismo contexto de datos: van de a una, nunca en paralelo, como «Para resolver».
        foreach (var source in sources)
        {
            var scope = new NotificationContext(context.UserId, context.Access, context.Permissions, context.CompanyPermissions);
            try
            {
                var listed = await isolation.RunAsync(ct => source.ListAsync(scope, ct), cancellationToken);
                if (listed.All(Fits))
                {
                    items.AddRange(listed.Select(item => item.Text.Length > 0
                        ? item : item with { Text = Describe(source.Texts, item.Kind, item.Params) }).ToArray());
                    missing.UnionWith(scope.Missing);
                    continue;
                }
                LogSourceOutsideContract(logger, source.GetType().Name);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception exception)
            {
                ExceptionLog.Write(logger, source.GetType().Name, exception);
            }
            var culture = CultureInfo.CurrentUICulture;
            var name = scope.Authorized && source.Area is { } area
                ? source.Texts.GetString($"Notice.Source.{area}", culture) : null;
            missing.Add(name ?? CapabilityTexts.Get("Notice.Unavailable", culture));
        }
        return ([
            .. items.DistinctBy(item => item.Id, StringComparer.Ordinal)
                .OrderBy(item => item.Group == NotificationItem.News)
                .ThenByDescending(item => item.OccurredAtUtc)
                .ThenBy(item => item.Id, StringComparer.Ordinal)
                .Take(NotificationListResponse.Limit),
        ], [.. missing.Take(NotificationListResponse.Limit)]);
    }

    // Las etiquetas se insertan de una vez. Un nombre que contiene otra etiqueta nunca se vuelve a interpretar.
    internal static string Describe(ResourceManager texts, string kind, IReadOnlyDictionary<string, string> values)
    {
        var culture = CultureInfo.CurrentUICulture;
        var format = texts.GetString($"Notice.{kind}", culture);
        if (format is null) return CapabilityTexts.Get("Notice.Generic", culture);
        return Placeholder().Replace(format, match => values.GetValueOrDefault(match.Groups[1].Value, string.Empty));
    }

    [GeneratedRegex(@"\{([A-Za-z]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    /// <summary>
    /// Lo que publica el contrato: un id de hasta 160, sin barras porque viaja en la ruta de marcar leído, una clave, un
    /// instante UTC y el destino en el front.
    /// </summary>
    private static bool Fits(NotificationItem item) =>
        !string.IsNullOrWhiteSpace(item.Id) && item.Id.Length <= TextLimits.NotificationId && !item.Id.Contains('/')
        && !string.IsNullOrWhiteSpace(item.Kind) && item.OccurredAtUtc.Kind == DateTimeKind.Utc
        && item.Link.StartsWith('/') && item.Params is not null;

    [LoggerMessage(Level = LogLevel.Error, Message = "Notification source {Source} returned an item outside the contract")]
    private static partial void LogSourceOutsideContract(ILogger logger, string source);
}
