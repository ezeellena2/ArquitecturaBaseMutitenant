using System.CodeDom.Compiler;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-674: la Api corre en varias copias y cada una atiende a todas las organizaciones. Lo que un campo guarda en memoria y
/// cambia entre pedidos lo ve otro pedido de la misma copia, y la otra copia no lo tiene. Se rechazan los campos
/// <c>static</c> que no son <c>readonly</c> y los campos (de instancia o <c>static</c>) de colecciones concurrentes, que
/// existen para cambiar mientras otros las leen. Una tabla <c>static readonly</c> que se arma al iniciar (un
/// <c>Dictionary</c> de solo lectura, como <c>OrganizationAuditCategories</c>) queda permitida. Lo que sí guarda estado por
/// copia a propósito está en la lista, con su motivo.
/// </summary>
public sealed class SharedMemoryStateTests
{
    private static readonly Assembly[] ProductionAssemblies =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Domain"),
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    // Tipo.campo → por qué el estado en memoria es correcto ahí.
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        ["WhatsAppBroadcastLimitGuard._failures"] =
            "cuenta por copia las vueltas sin tope de Meta; otra copia empieza de cero y la pausa llega unas vueltas más tarde (KAN-109).",
        ["ScheduledJobLocks._active"] = "los advisory locks de sesión que esta copia tiene tomados, para soltarlos al apagarse.",
        ["SchedulingRegistration._serializerConfigured"] = "la configuración global del serializador de Hangfire, una vez por proceso.",
        ["QueuedMessageTypeNaming.Identities"] = "el nombre estable de cada tipo de mensaje, igual en toda copia que conoce el tipo.",
        ["QueuedMessageTypeNaming._installed"] = "instala una vez por proceso el nombre de los tipos en Wolverine.",
        ["QueryableExtensions.MemberAccessors"] = "caché de metadatos del código (accesores por miembro), igual en toda copia.",
        ["RedisAssistantTurnNotifier._hubs"] = "las suscripciones a Redis de las conexiones abiertas en esta copia.",
        ["OutboxFairnessCursor._lastByPriority"] =
            "el turno de la rotación entre organizaciones de esta copia; otra copia rota por su lado (ADR 0066 §6).",
        ["EmailTemplateRenderer.Templates"] = "caché de las plantillas de correo embebidas en el ensamblado, igual en toda copia.",
        ["LocalExclusiveSlots._taken"] = "los lugares de la copia cuando no hay Redis (ADR 0058).",
        ["RedisRateLimitCounter._seen"] = "lo último que vio de cada cuota, para sembrar el respaldo de PostgreSQL si Redis cae (ADR 0052).",
        ["RedisRateLimitCounter._recoveringUntilTicks"] = "hasta cuándo esta copia sube cada cuota a lo que contó PostgreSQL al volver Redis.",
    };

    [Fact]
    public void No_field_keeps_state_that_requests_or_copies_share_outside_the_list()
    {
        var found = ProductionAssemblies.SelectMany(assembly => assembly.GetTypes()).SelectMany(Offenders).ToList();

        Assert.True(found.TrueForAll(Allowed.ContainsKey),
            "Estado compartido en memoria fuera de la lista (KAN-674): " + string.Join(", ", found.Where(field => !Allowed.ContainsKey(field))));
        Assert.Empty(Allowed.Keys.Except(found, StringComparer.Ordinal));
    }

    [Fact]
    public void Detector_rejects_mutable_statics_and_concurrent_collections()
    {
        Assert.Equal(
            new[] { $"{Name(typeof(Probe))}.Count", $"{Name(typeof(Probe))}.Items", $"{Name(typeof(Probe))}.Seen" },
            Offenders(typeof(Probe)).Order(StringComparer.Ordinal));
        Assert.Empty(Offenders(typeof(ReadOnlyProbe)));
    }

    [Fact]
    public void Detector_sees_static_auto_properties()
    {
        // Su campo lo genera el compilador: se juzga igual que uno escrito a mano, con el nombre de la propiedad.
        Assert.Equal(
            new[] { $"{Name(typeof(PropertyProbe))}.Cache", $"{Name(typeof(PropertyProbe))}.Count" },
            Offenders(typeof(PropertyProbe)).Order(StringComparer.Ordinal));
        Assert.Empty(Offenders(typeof(ReadOnlyPropertyProbe)));
    }

    /// <summary>Los campos de <paramref name="type"/> que guardan estado compartido, como «Tipo.campo».</summary>
    private static IEnumerable<string> Offenders(Type type)
    {
        if (IsGenerated(type)) yield break;
        const BindingFlags Declared = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.DeclaredOnly;
        foreach (var field in type.GetFields(Declared))
        {
            // El campo de una propiedad automática («<Count>k__BackingField») es del compilador, pero guarda lo mismo que uno
            // escrito a mano: se juzga igual y se nombra por su propiedad. Los demás campos generados se saltean.
            var property = BackingFieldOf(field);
            if (field.IsLiteral || (property is null && (field.Name.Contains('<', StringComparison.Ordinal) || IsGenerated(field))))
                continue;
            var mutableStatic = field.IsStatic && !field.IsInitOnly;
            if (mutableStatic || IsConcurrentCollection(field.FieldType)) yield return $"{Name(type)}.{property ?? field.Name}";
        }
    }

    private static string? BackingFieldOf(FieldInfo field) =>
        field.Name.StartsWith('<') && field.Name.EndsWith(">k__BackingField", StringComparison.Ordinal)
            ? field.Name[1..field.Name.IndexOf('>', StringComparison.Ordinal)]
            : null;

    private static bool IsConcurrentCollection(Type type) =>
        type.Namespace == typeof(ConcurrentDictionary<,>).Namespace
        || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ConditionalWeakTable<,>));

    private static bool IsGenerated(MemberInfo member) =>
        member.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
        || member.IsDefined(typeof(GeneratedCodeAttribute), inherit: false)
        || (member.DeclaringType is { } owner && IsGenerated(owner));

    private static string Name(Type type) => (type.FullName ?? type.Name).Split('.')[^1].Replace('+', '.');

    private static class Probe
    {
        internal static int Count = 1;
        internal static List<string> Items = [];
        internal static readonly ConcurrentDictionary<string, int> Seen = new();
    }

    private static class PropertyProbe
    {
        internal static int Count { get; set; }
        internal static ConcurrentDictionary<string, int> Cache { get; } = new();
    }

    private static class ReadOnlyPropertyProbe
    {
        internal static int Limit { get; } = 3;
        internal static string Label { get; } = "a";
    }

    private sealed class ReadOnlyProbe
    {
        internal const int Limit = 3;
        internal static readonly Dictionary<string, int> Table = new() { ["a"] = 1 };
        private readonly List<string> _local = [];

        internal int Size => _local.Count + Table.Count + Limit;
    }
}
