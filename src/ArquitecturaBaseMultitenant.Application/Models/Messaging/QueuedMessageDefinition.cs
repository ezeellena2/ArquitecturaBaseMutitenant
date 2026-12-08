using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>
/// Declaración de un mensaje durable encolado por <see cref="IMessageQueue"/>: su tipo CLR, su identidad estable
/// <c>&lt;área&gt;.&lt;qué&gt;</c> (ADR 0060 y 0076 §4), las esperas de sus reintentos, si requiere el anillo de claves y
/// si puede encolarse hacia una organización desde una ingesta de sistema sin usuario ni alcance activo (como un webhook
/// multi-organización firmado por un proveedor, ADR 0076 §3).
/// </summary>
public sealed partial record QueuedMessageDefinition(
    Type MessageType,
    string Identity,
    IReadOnlyList<TimeSpan> RetryDelays,
    bool RequiresKeyRing,
    bool AllowsSystemRouting = false)
{
    public static QueuedMessageDefinition For<TMessage>(
        string identity,
        IReadOnlyList<TimeSpan> retryDelays,
        bool requiresKeyRing = false,
        bool allowsSystemRouting = false)
        where TMessage : class, IQueuedMessage
    {
        if (!IsValidIdentity(identity))
        {
            throw new ArgumentException(
                "Message identity must follow '<area>.<name>' in lowercase ASCII with hyphens.",
                nameof(identity));
        }

        ArgumentNullException.ThrowIfNull(retryDelays);
        var copy = new TimeSpan[retryDelays.Count];
        for (var index = 0; index < retryDelays.Count; index++)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(retryDelays[index], TimeSpan.Zero, nameof(retryDelays));
            copy[index] = retryDelays[index];
        }

        return new QueuedMessageDefinition(typeof(TMessage), identity, Array.AsReadOnly(copy), requiresKeyRing, allowsSystemRouting);
    }

    /// <summary>
    /// Arma una secuencia de esperas que empieza en <paramref name="first"/>, duplica cada paso hasta
    /// <paramref name="max"/> y suma pasos hasta alcanzar o superar <paramref name="total"/> (ADR 0075 §8 y 0076 §4).
    /// </summary>
    public static IReadOnlyList<TimeSpan> DoublingDelays(TimeSpan first, TimeSpan max, TimeSpan total)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(first, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(max, first);
        ArgumentOutOfRangeException.ThrowIfLessThan(total, first);

        var delays = new List<TimeSpan>();
        var current = first;
        var elapsed = TimeSpan.Zero;
        while (elapsed < total)
        {
            var step = current <= max ? current : max;
            delays.Add(step);
            elapsed += step;
            current = step < max && step <= TimeSpan.MaxValue / 2 && step * 2 <= max
                ? step * 2
                : max;
        }

        return delays.AsReadOnly();
    }

    public static bool IsValidIdentity(string? identity) =>
        !string.IsNullOrEmpty(identity) && IdentityPattern().IsMatch(identity);

    [GeneratedRegex(@"^[a-z][a-z0-9]*(?:-[a-z0-9]+)*\.[a-z][a-z0-9]*(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentityPattern();
}
