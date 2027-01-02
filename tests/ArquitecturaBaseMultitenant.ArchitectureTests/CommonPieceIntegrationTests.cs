using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Engagement;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Que cada área conteste, por cada pieza común, si se integra, con qué clase, o por qué no (<c>docs/rules/integrarse-con-lo-comun.md</c>).
/// Las respuestas están en <c>CommonPieces.txt</c> y se comparan con el código compilado. Un módulo, una carpeta de servicios o una pieza
/// nuevos fallan hasta que alguien conteste por todas las áreas.
/// <para>
/// No juzga si un motivo es bueno, ni descubre una pieza común que nadie declaró acá, ni ve a quien toma un puerto por fuera del
/// constructor: eso lo mira la revisión.
/// </para>
/// </summary>
public sealed partial class CommonPieceIntegrationTests
{
    private const string ListFile = "CommonPieces.txt";
    private const string Card = "docs/rules/integrarse-con-lo-comun.md";
    private const string Yes = "sí";
    private const string No = "no";
    private const string Pending = "pendiente";

    // Lo que es de la pieza misma y no de un área. En la lista puede figurar solo con «sí».
    private const string Common = "comun";

    // A1 exige la decisión antes de B1. Sin componente entregado todavía no se puede acreditar un «sí».
    private const string PlannedView = "vista";

    // Un motivo dice algo: «no aplica» o «más adelante» no alcanzan.
    private const int MinimumWords = 5;

    // De qué área es cada carpeta de Application/Services y de Api/Controllers. Las de los módulos salen solas.
    private static readonly Dictionary<string, string> Folders = new(StringComparer.Ordinal)
    {
        ["Account"] = "cuenta",
        ["Auth"] = "cuenta",
        ["Identity"] = "cuenta",
        ["Legal"] = "cuenta",
        ["Profile"] = "cuenta",
        ["Branding"] = "marca",
        ["OrganizationSettings"] = "organizacion",
        ["Invitations"] = "usuarios",
        ["OrganizationUsers"] = "usuarios",
        ["Roles"] = "usuarios",
        ["Companies"] = "empresas",
        ["PublicSite"] = "pagina-publica",
        ["Personal"] = "personal",
        ["Auditing"] = "plataforma",
        ["Platform"] = "plataforma",
        ["Capabilities"] = Common,
        ["ConversationTopics"] = Common,
        ["Features"] = Common,
        ["Files"] = Common,
        ["Home"] = Common,
        ["Idempotency"] = Common,
        ["Messaging"] = Common,
        ["Notifications"] = Common,
        ["OpenRouter"] = Common,
        ["ReferenceData"] = Common,
    };

    // Las piezas comunes y cómo se reconoce, en el código, a quien se integra. Una nueva se suma acá, en la lista y en la ficha.
    private static readonly Piece[] Pieces =
    [
        new("preguntar", type => Implements(type, typeof(IReadCapabilitySource))),
        new("hacer", type => Implements(type, typeof(IAssistantActionSource))),
        new("reportes", type => Implements(type, typeof(IReportDatasetSource))),
        new("ayuda", null),
        new("icono", type => Implements(type, typeof(IAssistantScreenSource))),
        new("whatsapp", type => Implements(type, [.. NoticeChannels, typeof(IConversationAgent), typeof(IStructuredFormSource)])
            || Uses(type, NoticeChannels)),
        new("resolver", type => Implements(type, typeof(IPendingItemSource), typeof(INotificationSource))),
        // Las tarjetas del núcleo las arma Inicio, sin puerto: se reconocen por su nombre.
        new("inicio", type => Implements(type, typeof(IModuleHomeCardSource), typeof(IConsumerInteractionSource))
            || type.Name is "OrganizationHomeAreasBuilder" or "MemberHomeCompaniesBuilder"),
        new("en-vivo", type => Implements(type, typeof(ILiveNoticeTopicGuard)) || Uses(type, typeof(ILiveNoticeOutbox))),
        new("formularios", type => Implements(type, StructuredData) || Uses(type, StructuredData)),
        new("archivos", type => Implements(type, typeof(IFileUseContributor))),
        new("baja-de-cuenta", type => Implements(type, typeof(IAccountDeletionParticipant))),
        new("fin-de-membresia", type => Implements(type, MembershipEnd) || Uses(type, MembershipEnd)),
        new("modulo", type => Implements(type, typeof(IFeatureDefinitionContributor), typeof(IModuleLimitContributor), typeof(IModuleActivationObserver))),
        new("trabajos", type => Implements(type, typeof(IQueuedMessageContributor), typeof(IBackgroundSafetyNetParticipant))),
        new("paneles", type => Implements(type, typeof(IScheduledJob), typeof(IWorkFunctionContributor), typeof(IQueuedMessageContributor), typeof(IWorkBacklogReader))),
        new("auditoria", type => Implements(type, typeof(IAuditable), typeof(IAuditTextSource))
            || Uses(type, typeof(IAuditLog), typeof(ISecurityEventRepository))),
        new("membrete", type => Uses(type, typeof(OrganizationLetterheadBuilder))),
        new("no-repetir", type => Implements(type, typeof(IDurableIdempotencyContributor))
            || type.GetMethods().Any(method => method.IsDefined(typeof(IdempotentAttribute), inherit: true))),
    ];

    private static Type[] NoticeChannels => [typeof(ILoginCodeChannel), typeof(IInvitationChannel), typeof(IAccountNoticeChannel)];

    private static Type[] StructuredData =>
        [typeof(IStructuredFormSource), typeof(IStructuredRecordSink), typeof(IStructuredAuthoring), typeof(IStructuredDocumentSink)];

    private static Type[] MembershipEnd => [typeof(IMembershipEndParticipant), typeof(IMembershipRetentionParticipant)];

    [Fact]
    public void Every_area_answers_every_common_piece_and_the_code_agrees()
    {
        Type[] types = [.. new[] { "Domain", "Application", "Infrastructure", "Api" }
            .SelectMany(layer => Assembly.Load("ArquitecturaBaseMultitenant." + layer).GetTypes())];
        var joined = Pieces.ToDictionary(piece => piece.Name, piece => Joined(piece, types), StringComparer.Ordinal);

        // Que siga encontrando a quien ya se integró: si dejara de leer una pieza, todos los «no» pasarían callados.
        Assert.All(joined, piece => Assert.True(piece.Value.Length > 0, $"Nadie se integra con «{piece.Key}»: revisá cómo la reconoce la prueba."));

        joined.Add(PlannedView, []);
        var rows = Rows(File.ReadLines(PathOf($"tests/ArquitecturaBaseMultitenant.ArchitectureTests/{ListFile}")));
        AssertNone(Issues(rows, joined, Areas(InstalledModules.Names), path => File.Exists(PathOf(path))));
    }

    [Fact]
    public void Every_service_folder_belongs_to_an_area_or_is_a_common_piece() =>
        AssertNone(FolderIssues(FoldersIn("Application/Services"), FoldersIn("Api/Controllers"), Folders));

    [Fact]
    public void The_card_asks_about_every_piece()
    {
        var card = File.ReadAllText(PathOf(Card));
        var names = Pieces.Select(piece => piece.Name).Append(PlannedView);
        AssertNone([.. names.Where(name => !card.Contains($"`{name}`", StringComparison.Ordinal))
            .Select(name => $"{Card}: falta la fila de «{name}» en la tabla «Preguntate».")]);
    }

    [Fact]
    public void A_planned_view_needs_a_reason_or_a_task_and_cannot_claim_a_screen_as_delivery()
    {
        var joined = new Dictionary<string, Found[]>(StringComparer.Ordinal) { [PlannedView] = [] };
        var rows = Rows(["vista | usuarios | sí | RoleScreenSource"]);
        var issues = Issues(rows, joined, ["usuarios", "empresas"], _ => false);

        Assert.Contains(issues, issue => issue.StartsWith("vista | empresas: falta la respuesta", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Contains("RoleScreenSource no existe o no se integra", StringComparison.Ordinal));
    }

    [Fact]
    public void The_control_flags_each_missing_or_false_answer()
    {
        var joined = new Dictionary<string, Found[]>(StringComparer.Ordinal)
        {
            ["avisar"] = [new("RolesNotice", "usuarios"), new("SalesNotice", "Ventas"), new("SharedNotice", null)],
            ["guardar"] = [new("RolesFile", "usuarios")],
        };
        var rows = Rows(
        [
            "# un comentario",
            "avisar | usuarios | sí | OldNotice",
            "avisar | Ventas | no | Porque nadie espera nada de esta área",
            "avisar | empresas | sí | RolesNotice",
            "avisar | empresas | no | Porque ya contestó en la fila de arriba",
            "guardar | usuarios | pendiente | KAN-1: falta mudar los que ya tenía",
            "guardar | Ventas | no | no aplica",
            "guardar | empresas | pendiente | se hace más adelante, en docs/no-existe.md",
            "guardar | Compras | no | Porque esta área no existe acá",
        ]);

        var issues = Issues(rows, joined, ["empresas", "usuarios", "Ventas", "Nuevo"], path => path == "docs/existe.md");

        Assert.Collection(issues.Order(StringComparer.Ordinal),
            issue => Assert.StartsWith("avisar | Nuevo: falta la respuesta", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("avisar | Ventas: dice «no» y ya se integra con SalesNotice", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("avisar | empresas: RolesNotice vive en «usuarios»", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("avisar | empresas: tiene más de una respuesta", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("avisar | usuarios: OldNotice no existe o no se integra", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("avisar: SharedNotice se integra y no se sabe de qué área es", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("guardar | Compras: no es una pieza o un área", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("guardar | Nuevo: falta la respuesta", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("guardar | Ventas: el motivo no explica nada", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("guardar | empresas: «pendiente» no dice dónde está anotado", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("guardar | usuarios: dice «pendiente» y ya se integra con RolesFile", issue, StringComparison.Ordinal));
        Assert.Throws<FormatException>(() => Rows(["avisar | usuarios | quizás | RolesNotice"]));
        Assert.Throws<FormatException>(() => Rows(["avisar | usuarios | no | "]));
    }

    [Fact]
    public void The_control_accepts_true_answers()
    {
        var joined = new Dictionary<string, Found[]>(StringComparer.Ordinal)
        {
            ["avisar"] = [new("RolesNotice", "usuarios"), new("SalesNotice", "usuarios"), new("SharedNotice", null)],
        };
        var rows = Rows(
        [
            "avisar | usuarios | sí | RolesNotice",
            "avisar | Ventas | sí | usuarios/SalesNotice",
            "avisar | comun | sí | SharedNotice",
            "avisar | empresas | pendiente | Enterarse de una empresa nueva: docs/existe.md, tarea B1",
            "avisar | personal | pendiente | Enterarse de un mensaje nuevo, en KAN-12",
        ]);

        Assert.Empty(Issues(rows, joined, ["empresas", "personal", "usuarios", "Ventas"], path => path == "docs/existe.md"));
    }

    [Fact]
    public void The_control_recognizes_who_joins_a_piece_and_who_does_not()
    {
        var piece = new Piece("sonda", type => Implements(type, typeof(IProbePort)) || Uses(type, typeof(IProbePort)));

        Assert.Equal(["ProbeListener", "ProbeSource", "ProbeUser"],
            Joined(piece, typeof(CommonPieceIntegrationTests).GetNestedTypes(BindingFlags.NonPublic)).Select(found => found.Name).Order(StringComparer.Ordinal));
        Assert.Equal("usuarios", HomeOf("ArquitecturaBaseMultitenant.Application.Services.Roles"));
        Assert.Equal("cuenta", HomeOf("ArquitecturaBaseMultitenant.Api.Controllers.Account"));
        Assert.Null(HomeOf("ArquitecturaBaseMultitenant.Application.Services.Home"));
        Assert.Null(HomeOf("ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers"));
        Assert.All(InstalledModules.Names, module =>
        {
            Assert.Equal(module, HomeOf($"ArquitecturaBaseMultitenant.Infrastructure.Modules.{module}.Persistence"));
            Assert.Equal(module, HomeOf($"ArquitecturaBaseMultitenant.Domain.{module}"));
        });
        Assert.Contains("Nuevo", Areas(["Nuevo"]));
    }

    [Fact]
    public void The_control_flags_a_new_folder_and_one_that_is_gone()
    {
        var issues = FolderIssues(["Roles", "Billing"], ["Account"],
            new Dictionary<string, string> { ["Roles"] = "usuarios", ["Account"] = "cuenta", ["Old"] = Common });

        Assert.Collection(issues,
            issue => Assert.StartsWith("Application/Services/Billing no dice de qué área es", issue, StringComparison.Ordinal),
            issue => Assert.StartsWith("Old ya no es una carpeta", issue, StringComparison.Ordinal));
    }

    private static string[] Areas(IEnumerable<string> modules) =>
        [.. Folders.Values.Where(area => area != Common).Distinct(StringComparer.Ordinal), .. modules];

    private static List<Row> Rows(IEnumerable<string> lines) =>
    [
        .. lines.Where(line => line.Length > 0 && line[0] != '#')
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries) is
                [{ Length: > 0 } piece, { Length: > 0 } area, (Yes or No or Pending) and var answer, { Length: > 0 } detail]
                ? new Row(piece, area, answer, detail)
                : throw new FormatException($"{ListFile}: «{line}» no dice pieza | área | {Yes}, {No} o {Pending} | clase, motivo o tarea.")),
    ];

    private static List<string> Issues(List<Row> rows, Dictionary<string, Found[]> joined, string[] areas, Func<string, bool> exists)
    {
        var known = rows.Where(row => joined.ContainsKey(row.Piece) && (areas.Contains(row.Area) || row is { Area: Common, Answer: Yes })).ToList();
        var answered = known.Select(row => (row.Piece, row.Area)).ToHashSet();
        return
        [
            .. rows.Except(known).Select(row => $"{row.Piece} | {row.Area}: no es una pieza o un área de hoy. Corregila o sacala de {ListFile}."),
            .. known.GroupBy(row => (row.Piece, row.Area)).Where(group => group.Count() > 1)
                .Select(group => $"{group.Key.Piece} | {group.Key.Area}: tiene más de una respuesta. Dejá una sola."),
            .. joined.Keys.SelectMany(piece => areas.Where(area => !answered.Contains((piece, area)))
                .Select(area => $"{piece} | {area}: falta la respuesta. Preguntate si le sirve ({Card}) y sumá su fila a {ListFile}: "
                    + $"{Yes} con la clase, {No} con el motivo o {Pending} con su tarea.")),
            .. known.Where(row => row.Answer == Yes).SelectMany(row => FalseYes(row, joined[row.Piece])),
            .. known.Where(row => row.Answer != Yes).SelectMany(row => WeakNo(row, exists)),
            .. joined.SelectMany(piece => Unanswered(piece.Key, piece.Value, [.. known.Where(row => row.Piece == piece.Key)])),
        ];
    }

    // Cada clase que nombra un «sí» existe y se integra. La que vive en la carpeta de otra área lo dice adelante.
    private static IEnumerable<string> FalseYes(Row row, Found[] joined)
    {
        foreach (var cited in row.Cited)
        {
            var name = cited[(cited.IndexOf('/', StringComparison.Ordinal) + 1)..];
            if (joined.FirstOrDefault(found => found.Name == name) is not { } found)
            {
                yield return $"{row.Piece} | {row.Area}: {name} no existe o no se integra con esta pieza. Nombrá la clase que lo hace o cambiá la respuesta.";
            }
            else if (cited != (found.Home is null || found.Home == row.Area ? name : $"{found.Home}/{name}"))
            {
                yield return $"{row.Piece} | {row.Area}: {name} vive en «{found.Home ?? Common}». Escribila como "
                    + $"{(found.Home is null || found.Home == row.Area ? name : $"{found.Home}/{name}")}, o nombrá una propia.";
            }
        }
    }

    private static IEnumerable<string> WeakNo(Row row, Func<string, bool> exists)
    {
        if (row.Detail.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < MinimumWords)
        {
            yield return $"{row.Piece} | {row.Area}: el motivo no explica nada. Decí por qué a esa área no le sirve, o qué ganaría una persona.";
        }

        if (row.Answer == Pending && !Ticket().IsMatch(row.Detail) && !RepositoryPath().Matches(row.Detail).Any(match => exists(match.Value)))
        {
            yield return $"{row.Piece} | {row.Area}: «{Pending}» no dice dónde está anotado. Nombrá su KAN o el plan que lo tiene; si no está en ninguno, "
                + "sumalo a docs/backlog.md.";
        }
    }

    // Una clase es del área que la nombra; si nadie la nombra, de la que tiene su carpeta.
    private static IEnumerable<string> Unanswered(string piece, Found[] joined, Row[] rows)
    {
        var cited = rows.Where(row => row.Answer == Yes).SelectMany(row => row.Cited)
            .Select(name => name[(name.IndexOf('/', StringComparison.Ordinal) + 1)..]).ToHashSet(StringComparer.Ordinal);
        foreach (var found in joined.Where(found => !cited.Contains(found.Name)))
        {
            if (found.Home is null)
            {
                yield return $"{piece}: {found.Name} se integra y no se sabe de qué área es. Nombrala en el «{Yes}» de su área en {ListFile}, o en el de "
                    + $"«{Common}» si es de la pieza.";
            }
            else if (rows.FirstOrDefault(row => row.Area == found.Home && row.Answer != Yes) is { } row)
            {
                yield return $"{piece} | {row.Area}: dice «{row.Answer}» y ya se integra con {found.Name}. Cambiá la respuesta a «{Yes}».";
            }
        }
    }

    private static List<string> FolderIssues(string[] services, string[] controllers, Dictionary<string, string> folders) =>
    [
        .. services.Where(folder => !folders.ContainsKey(folder))
            .Select(folder => $"Application/Services/{folder} no dice de qué área es. Sumala a {nameof(Folders)} en {nameof(CommonPieceIntegrationTests)}: "
                + $"con su área, que contesta por cada pieza en {ListFile}, o como «{Common}» si es una pieza que usan las demás."),
        .. folders.Keys.Except([.. services, .. controllers], StringComparer.Ordinal)
            .Select(folder => $"{folder} ya no es una carpeta de Application/Services ni de Api/Controllers: sacala de {nameof(Folders)}."),
    ];

    private static Found[] Joined(Piece piece, IEnumerable<Type> types) => piece.Joins is { } joins
        ? [.. types.Where(type => type is { IsClass: true, IsAbstract: false } && joins(type)).Select(type => new Found(type.Name, HomeOf(type.Namespace ?? string.Empty)))]
        : HelpArticles();

    private static bool Implements(Type type, params Type[] ports) => ports.Any(port => port.IsAssignableFrom(type));

    // Quien recibe el puerto por el constructor, solo o en una lista.
    private static bool Uses(Type type, params Type[] ports) => type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        .SelectMany(constructor => constructor.GetParameters())
        .Any(parameter => ports.Contains(parameter.ParameterType) || parameter.ParameterType.GenericTypeArguments.Any(ports.Contains));

    /// <summary>El área de una carpeta, o null si es de una pieza común o de una capa que no se divide por área.</summary>
    private static string? HomeOf(string @namespace)
    {
        var folder = @namespace.Split('.') switch
        {
            [_, "Domain", var module, ..] when InstalledModules.Names.Contains(module) => module,
            [_, "Application", "Services", var service, ..] => Folders.GetValueOrDefault(service),
            [_, "Api", "Controllers", var controller, ..] => Folders.GetValueOrDefault(controller),
            _ => InstalledModules.ModuleOf(@namespace),
        };
        return folder == Common ? null : folder;
    }

    // La ayuda no es una clase: son los artículos del índice del Asistente. Los de un módulo empiezan con su nombre.
    private static Found[] HelpArticles()
    {
        var articles = PathOf("src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Help/Articles");
        return Directory.EnumerateFiles(articles, "index.json", SearchOption.AllDirectories).SelectMany(path =>
        {
            using var index = JsonDocument.Parse(File.ReadAllText(path));
            return index.RootElement.EnumerateArray().Select(article => article.GetProperty("topicKey").GetString()!)
                .Select(topic => new Found(topic, InstalledModules.Names.FirstOrDefault(module => topic.StartsWith(module + ".", StringComparison.OrdinalIgnoreCase))))
                .ToArray();
        }).ToArray();
    }

    private static string[] FoldersIn(string path) =>
        [.. Directory.GetDirectories(PathOf("src/ArquitecturaBaseMultitenant." + path)).Select(folder => Path.GetFileName(folder)).Order(StringComparer.Ordinal)];

    private static string PathOf(string path) => Path.Combine(SolutionRoot.FullPath, path);

    private static void AssertNone(List<string> issues) => Assert.True(issues.Count == 0, string.Join(Environment.NewLine, issues));

    [GeneratedRegex(@"\bKAN-\d+\b", RegexOptions.CultureInvariant)]
    private static partial Regex Ticket();

    [GeneratedRegex(@"\b(?:docs|src|tests)/[\w./-]+\.\w+", RegexOptions.CultureInvariant)]
    private static partial Regex RepositoryPath();

    /// <summary>Una pieza y cómo se reconoce a quien se integra. Sin regla, son los artículos de ayuda.</summary>
    private sealed record Piece(string Name, Func<Type, bool>? Joins);

    /// <summary>Lo que se integra con una pieza y el área de su carpeta, si la tiene.</summary>
    private sealed record Found(string Name, string? Home);

    private sealed record Row(string Piece, string Area, string Answer, string Detail)
    {
        public string[] Cited => Detail.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

#pragma warning disable CA1812, CA1823, CS9113 // Casos de control que se leen por reflexión, nunca se instancian.
    private interface IProbePort;

    private sealed class ProbeSource : IProbePort;

    private sealed class ProbeUser(IProbePort port);

    private sealed class ProbeListener(IEnumerable<IProbePort> ports);

    private abstract class ProbeBase : IProbePort;

    private sealed class ProbeStranger(string name);
#pragma warning restore CA1812, CA1823, CS9113
}
