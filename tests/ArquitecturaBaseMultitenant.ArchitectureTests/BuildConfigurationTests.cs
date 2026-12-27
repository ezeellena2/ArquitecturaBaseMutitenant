using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Comprueba la versión del SDK, los analizadores y las acciones de CI fijadas por el proyecto. Evita que
/// el entorno de compilación cambie sin una decisión explícita.
/// </summary>
public sealed partial class BuildConfigurationTests
{
    private static readonly Dictionary<string, (string Sha, string Version)> ActionPins =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["checkout"] = ("3d3c42e5aac5ba805825da76410c181273ba90b1", "v7.0.1"),
            ["setup-dotnet"] = ("67a3573c9a986a3f9c594539f4ab511d57bb3ce9", "v4.3.1"),
            ["setup-node"] = ("49933ea5288caeca8642d1e84afbd3f7d6820020", "v4.4.0"),
            ["upload-artifact"] = ("ea165f8d65b6e75b540449e92b4886f43607fa02", "v4.6.2"),
        };

    [Fact]
    public void Sdk_stays_in_the_10_0_400_feature_band()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "global.json")));
        var sdk = document.RootElement.GetProperty("sdk");

        Assert.Equal("10.0.400", sdk.GetProperty("version").GetString());
        Assert.Equal("latestPatch", sdk.GetProperty("rollForward").GetString());
    }

    [Fact]
    public void Analyzer_level_is_explicitly_pinned_to_dotnet_10()
    {
        var document = XDocument.Load(Path.Combine(SolutionRoot.FullPath, "Directory.Build.props"));

        Assert.Equal("10.0-recommended", Assert.Single(document.Descendants("AnalysisLevel")).Value);
    }

    /// <summary>
    /// El CI reparte los tests en trabajos paralelos (2/12): las unitarias corren en un lazo de proyectos, las de arquitectura
    /// en su trabajo y la integración en las partes que arma <c>scripts/tocado</c> según lo que cambió. Cada proyecto de tests de la solución tiene que correr
    /// en alguno, para que uno nuevo no quede afuera.
    /// </summary>
    [Fact]
    public void Backend_ci_tests_every_test_project_of_the_solution_and_pins_official_action_commits()
    {
        const string Prefix = "ArquitecturaBaseMultitenant.";
        const string Integration = "Api.IntegrationTests";
        const string Architecture = "ArchitectureTests";
        var workflow = File.ReadAllText(Path.Combine(SolutionRoot.FullPath, ".github", "workflows", "ci.yml"));
        var solution = XDocument.Load(Path.Combine(SolutionRoot.FullPath, "ArquitecturaBaseMultitenant.slnx"));
        var testProjects = solution.Descendants("Project")
            .Select(project => project.Attribute("Path")!.Value)
            .Where(path => path.StartsWith("tests/", StringComparison.Ordinal))
            .Select(path => Path.GetFileNameWithoutExtension(path)[Prefix.Length..])
            .Order(StringComparer.Ordinal)
            .ToArray();
        var fastLoop = Regex.Match(workflow, @"for proyecto in (?<projects>[^;\r\n]+); do", RegexOptions.CultureInvariant);

        Assert.True(fastLoop.Success, "El CI no corre los tests rápidos en su lazo de proyectos.");
        Assert.Equal(testProjects, fastLoop.Groups["projects"].Value.Split(' ').Append(Architecture).Append(Integration).Order(StringComparer.Ordinal));
        Assert.Contains($"dotnet test --project \"tests/{Prefix}$proyecto/{Prefix}$proyecto.csproj\"", workflow, StringComparison.Ordinal);
        Assert.Contains($"dotnet test --project tests/{Prefix}{Architecture}/{Prefix}{Architecture}.csproj", workflow, StringComparison.Ordinal);
        Assert.Contains($"dotnet test --project tests/{Prefix}{Integration}/{Prefix}{Integration}.csproj", workflow, StringComparison.Ordinal);
        Assert.Contains("include: ${{ fromJSON(needs.alcance.outputs.partes) }}", workflow, StringComparison.Ordinal);
        Assert.Contains("run: node scripts/arneses/reglas/alcance-ci.mjs", workflow, StringComparison.Ordinal);
        AssertActionPins(workflow, ["checkout", "setup-dotnet", "setup-node", "upload-artifact"]);
    }

    /// <summary>
    /// Un test colgado dejaba la corrida esperando las 6 horas que da GitHub sin decir cuál era (1/12): el job tiene su
    /// tope y el hangdump corta a los 10 minutos sin avance y deja la lista de los que seguían corriendo.
    /// </summary>
    [Fact]
    public void Backend_ci_cuts_a_hung_run_and_names_the_hung_tests()
    {
        var workflow = File.ReadAllText(Path.Combine(SolutionRoot.FullPath, ".github", "workflows", "ci.yml"));

        Assert.Matches(@"(?m)^    timeout-minutes: \d+\r?$", workflow);
        Assert.Contains("--hangdump --hangdump-timeout", workflow, StringComparison.Ordinal);
        Assert.Contains("*_hang.log", workflow, StringComparison.Ordinal);
    }

    [Fact]
    public void Backend_ci_verifies_versioned_openapi_and_assistant_actions_contracts()
    {
        var workflow = File.ReadAllText(Path.Combine(SolutionRoot.FullPath, ".github", "workflows", "ci.yml"));

        foreach (var path in new[]
        {
            "docs/contracts/openapi.json",
            "docs/contracts/assistant-actions.json",
            "docs/contracts/assistant-screens.json",
            "docs/contracts/assistant-capabilities.json",
        })
        {
            Assert.Contains($"test -f {path}", workflow, StringComparison.Ordinal);
            Assert.Contains($"git diff --exit-code -- {path}", workflow, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Backend_ci_fails_on_unformatted_code_before_building()
    {
        var workflow = File.ReadAllText(Path.Combine(SolutionRoot.FullPath, ".github", "workflows", "ci.yml"));
        var format = workflow.IndexOf("dotnet format ArquitecturaBaseMultitenant.slnx --verify-no-changes", StringComparison.Ordinal);

        Assert.True(format >= 0, "El CI del back no verifica el formato.");
        Assert.True(format < workflow.IndexOf("dotnet build ArquitecturaBaseMultitenant.slnx", StringComparison.Ordinal),
            "El formato se verifica antes de compilar.");
    }

    /// <summary>
    /// KAN-683: NuGetAudit viene prendido con el SDK y, con las advertencias como errores, una dependencia con una falla
    /// conocida corta el restore (NU1901 a NU1904). Nada más lo frena: <c>dotnet list package --vulnerable</c> sale con 0.
    /// Apagarlo, subir su nivel o sacar sus avisos de los errores es una decisión, no un arreglo; un aviso sin arreglo se
    /// calla de a uno con <c>NuGetAuditSuppress</c> (docs/despliegue/README.md).
    /// </summary>
    [Fact]
    public void Known_vulnerabilities_keep_breaking_the_nuget_restore()
    {
        var root = SolutionRoot.FullPath;
        var files = Directory.EnumerateFiles(root)
            .Concat(new[] { "src", "tests", "tools", ".github" }
                .Select(folder => Path.Combine(root, folder))
                .Where(Directory.Exists)
                .SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)))
            .Where(file => Path.GetExtension(file).ToUpperInvariant() is ".PROPS" or ".TARGETS" or ".CSPROJ" or ".RSP" or ".YML"
                || Path.GetFileName(file).Equals("nuget.config", StringComparison.OrdinalIgnoreCase))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

        var weakened = files.SelectMany(file => NugetAuditWeakenings(File.ReadAllText(file))
            .Select(setting => $"{Path.GetRelativePath(root, file)}: {setting}"));

        Assert.Empty(weakened);
        var props = XDocument.Load(Path.Combine(root, "Directory.Build.props"));
        Assert.Equal("true", Assert.Single(props.Descendants("TreatWarningsAsErrors")).Value);
    }

    [Theory]
    [InlineData("<NuGetAudit>false</NuGetAudit>")]
    [InlineData("<NuGetAudit Condition=\"'$(Configuration)' == 'Release'\">false</NuGetAudit>")]
    [InlineData("<TreatWarningsAsErrors Condition=\"'$(CI)' == 'true'\">false</TreatWarningsAsErrors>")]
    [InlineData("dotnet restore -nowarn:NU1903")]
    [InlineData("<NuGetAuditLevel>critical</NuGetAuditLevel>")]
    [InlineData("<NuGetAuditMode>direct</NuGetAuditMode>")]
    [InlineData("<NoWarn>$(NoWarn);NU1903</NoWarn>")]
    [InlineData("<WarningsNotAsErrors>NU1901;NU1902</WarningsNotAsErrors>")]
    [InlineData("<WarningsNotAsErrors>\n  NU1903\n</WarningsNotAsErrors>")]
    [InlineData("<NoWarn>\n  $(NoWarn);\n  NU1903\n</NoWarn>")]
    [InlineData("NoWarn: \"CS1591;NU1903\"")]
    [InlineData("env:\n  NoWarn: >-\n    CS1591;\n    NU1903\n")]
    [InlineData("env:\n  NoWarn: >- # motivo\n    NU1903\n")]
    [InlineData("<PackageReference Include=\"Newtonsoft.Json\" NoWarn=\"NU1904\" />")]
    [InlineData("<TreatWarningsAsErrors>false</TreatWarningsAsErrors>")]
    [InlineData("-p:NuGetAudit=false")]
    [InlineData("run: dotnet restore -p:TreatWarningsAsErrors=false")]
    [InlineData("NuGetAudit: 'false'")]
    [InlineData("<auditSources><clear /></auditSources>")]
    public void Nuget_audit_check_detects_each_way_of_weakening_it(string setting) =>
        Assert.NotEmpty(NugetAuditWeakenings(setting));

    [Theory]
    [InlineData("<NuGetAudit>true</NuGetAudit>")]
    [InlineData("<NuGetAuditLevel>low</NuGetAuditLevel>")]
    [InlineData("<WarningsAsErrors>$(WarningsAsErrors);NU1901;NU1902;NU1903;NU1904</WarningsAsErrors>")]
    [InlineData("<NoWarn>$(NoWarn);CS1591</NoWarn>\n<WarningsAsErrors>\n  NU1903\n</WarningsAsErrors>")]
    [InlineData("env:\n  NoWarn: CS1591\n  WarningsAsErrors: NU1903\n")]
    [InlineData("env:\n  NoWarn: >-\n    CS1591\n  WarningsAsErrors: NU1903\n")]
    [InlineData("- run: dotnet restore -p:NoWarn=CS1591\n- run: dotnet restore -p:WarningsAsErrors=NU1903")]
    [InlineData("<NuGetAudit Condition=\"'$(Configuration)' == 'Release'\">true</NuGetAudit>")]
    [InlineData("<NuGetAuditSuppress Include=\"https://github.com/advisories/GHSA-xxxx-xxxx-xxxx\" />")]
    [InlineData("<!-- Fijada por un aviso de NuGetAudit (NU1903). -->")]
    public void Nuget_audit_check_accepts_the_defaults_and_a_single_suppression(string setting) =>
        Assert.Empty(NugetAuditWeakenings(setting));

    [Fact]
    public void Backend_ci_audits_the_npm_dependencies_of_the_reference_data_generator()
    {
        var workflow = File.ReadAllText(Path.Combine(SolutionRoot.FullPath, ".github", "workflows", "ci.yml"));

        AssertAuditStepAlwaysBlocks(workflow, "Buscar dependencias con fallas conocidas del generador de datos");
        Assert.Matches(@"working-directory: scripts/datos-de-referencia\r?\n\s+run: npm audit --audit-level=high\r?\n", workflow);
    }

    [Fact]
    public void Front_ci_audits_its_npm_dependencies_when_the_sibling_checkout_is_present()
    {
        var workflowPath = Path.GetFullPath(Path.Combine(
            SolutionRoot.FullPath, "..", "ArquitecturaBaseMutitenantFront", ".github", "workflows", "ci.yml"));
        if (!File.Exists(workflowPath))
        {
            Console.WriteLine("Front checkout absent; skipping the cross-repository npm audit check.");
            return;
        }

        var workflow = File.ReadAllText(workflowPath);
        AssertAuditStepAlwaysBlocks(workflow, "Buscar dependencias con fallas conocidas");
        Assert.Matches(@"(?m)^\s+run: npm audit --audit-level=high\r?$", workflow);
    }

    // El paso corre aunque falle uno anterior (si no, un rojo de los tests tapa el aviso) y su falla frena el job.
    private static void AssertAuditStepAlwaysBlocks(string workflow, string stepName)
    {
        var step = Regex.Match(workflow, $@"(?ms)^(?<indent>[ \t]+)- name: {Regex.Escape(stepName)}\r?$.*?(?=^(?!\k<indent>\s)[ \t]*\S|\z)");
        Assert.True(step.Success, $"Falta el paso «{stepName}».");
        Assert.Matches(@"(?m)^\s+if: \$\{\{ !cancelled\(\) \}\}\r?$", step.Value);
        Assert.DoesNotMatch(@"(?m)^\s+continue-on-error:", step.Value);
    }

    /// <summary>
    /// KAN-686: la cobertura se publica sin umbral y los mutantes tardan demasiado para un PR, así que van aparte, una vez por
    /// semana y a pedido (tests.md).
    /// </summary>
    [Fact]
    public void Backend_ci_publishes_coverage_and_runs_mutation_testing_only_on_schedule_or_demand()
    {
        var workflows = Path.Combine(SolutionRoot.FullPath, ".github", "workflows");
        var ci = File.ReadAllText(Path.Combine(workflows, "ci.yml"));

        Assert.Contains("--coverage-output-format cobertura", ci, StringComparison.Ordinal);
        Assert.Contains("node scripts/cobertura/resumen.mjs TestResults/cobertura >> \"$GITHUB_STEP_SUMMARY\"", ci, StringComparison.Ordinal);
        Assert.Contains("name: cobertura-back", ci, StringComparison.Ordinal);
        Assert.DoesNotContain("mutantes", ci, StringComparison.OrdinalIgnoreCase);
        var mutants = File.ReadAllText(Path.Combine(workflows, "mutantes.yml"));
        AssertRunsOnlyOnScheduleOrDemand(mutants);
        Assert.Contains("run: node scripts/mutantes.mjs", mutants, StringComparison.Ordinal);
        AssertActionPins(mutants, ["checkout", "setup-dotnet", "setup-node", "upload-artifact"]);
    }

    [Fact]
    public void Front_ci_publishes_coverage_and_runs_mutation_testing_only_on_schedule_or_demand_when_the_sibling_checkout_is_present()
    {
        var workflows = Path.GetFullPath(Path.Combine(
            SolutionRoot.FullPath, "..", "ArquitecturaBaseMutitenantFront", ".github", "workflows"));
        if (!Directory.Exists(workflows))
        {
            Console.WriteLine("Front checkout absent; skipping the cross-repository coverage and mutation check.");
            return;
        }

        var ci = File.ReadAllText(Path.Combine(workflows, "ci.yml"));
        // La cobertura va en su trabajo, solo con la pasada completa de main: instrumentar hace vencer tests y no puede frenar un PR.
        Assert.Matches(@"(?m)^  cobertura:\r?\n    needs: alcance\r?\n    if: needs\.alcance\.outputs\.tipo == 'completa' && github\.event_name != 'pull_request' && github\.ref == 'refs/heads/main'\r?$", ci);
        Assert.Contains("run: npm test -- --coverage", ci, StringComparison.Ordinal);
        Assert.Contains("run: node scripts/tocado/probar.mjs", ci, StringComparison.Ordinal);
        Assert.DoesNotContain("mutantes", ci, StringComparison.OrdinalIgnoreCase);
        var mutants = File.ReadAllText(Path.Combine(workflows, "mutantes.yml"));
        AssertRunsOnlyOnScheduleOrDemand(mutants);
        Assert.Contains("run: npm run mutantes", mutants, StringComparison.Ordinal);
        AssertActionPins(mutants, ["checkout", "setup-node", "upload-artifact"], FrontActionPins());
    }

    [Fact]
    public void Front_ci_pins_the_same_official_actions_when_the_sibling_checkout_is_present()
    {
        var front = Path.GetFullPath(Path.Combine(SolutionRoot.FullPath, "..", "ArquitecturaBaseMutitenantFront"));
        var workflowPath = Path.Combine(front, ".github", "workflows", "ci.yml");
        if (!File.Exists(workflowPath))
        {
            Console.WriteLine("Front checkout absent; skipping the cross-repository CI pin check.");
            return;
        }

        AssertActionPins(File.ReadAllText(workflowPath), ["checkout", "setup-node", "upload-artifact"], FrontActionPins());
    }

    /// <summary>
    /// Base de la 12: con el depurador enganchado, el proveedor Debug escribe cada línea en la ventana de salida y frena la
    /// Api; en Development queda en Warning.
    /// </summary>
    [Fact]
    public void Development_keeps_the_debug_logging_provider_at_warning()
    {
        var developmentSettings = Path.Combine(SolutionRoot.FullPath, "src", "ArquitecturaBaseMultitenant.Api", "appsettings.Development.json");
        using var document = JsonDocument.Parse(File.ReadAllText(developmentSettings));

        Assert.Equal("Warning", document.RootElement.GetProperty("Logging").GetProperty("Debug").GetProperty("LogLevel")
            .GetProperty("Default").GetString());
    }

    /// <summary>
    /// Base de la 12: en Windows el cliente de Redis prueba primero <c>::1</c> y pierde unos dos segundos antes de ir a
    /// 127.0.0.1, donde Docker publica Redis; con el segundo de la ADR 0052 no conectaba nunca y la caché quedaba Degraded.
    /// En Development tiene 5 s; los demás ambientes siguen con el segundo, porque <c>appsettings.json</c> no lo cambia.
    /// </summary>
    [Fact]
    public void Development_gives_redis_five_seconds_to_connect()
    {
        var api = Path.Combine(SolutionRoot.FullPath, "src", "ArquitecturaBaseMultitenant.Api");
        using var development = JsonDocument.Parse(File.ReadAllText(Path.Combine(api, "appsettings.Development.json")));
        using var shared = JsonDocument.Parse(File.ReadAllText(Path.Combine(api, "appsettings.json")));

        Assert.Equal(5000, development.RootElement.GetProperty("Cache").GetProperty("ConnectTimeoutMilliseconds").GetInt32());
        Assert.False(shared.RootElement.TryGetProperty("Cache", out var cache)
            && cache.TryGetProperty("ConnectTimeoutMilliseconds", out _));
    }

    [Fact]
    public void Development_web_callback_matches_the_front_route_when_the_sibling_checkout_is_present()
    {
        const string callbackPath = "/auth/callback";
        var front = Path.GetFullPath(Path.Combine(SolutionRoot.FullPath, "..", "ArquitecturaBaseMutitenantFront"));
        var authConfigPath = Path.Combine(front, "src", "auth", "authConfig.ts");
        var routesPath = Path.Combine(front, "src", "app", "routes.tsx");
        if (!File.Exists(authConfigPath) || !File.Exists(routesPath))
        {
            Console.WriteLine("Front checkout absent; skipping the cross-repository OIDC callback check.");
            return;
        }

        var authConfig = File.ReadAllText(authConfigPath);
        Assert.Contains($"export const authCallbackPath = \"{callbackPath}\";", authConfig, StringComparison.Ordinal);
        Assert.Contains("redirect_uri: `${origin}${authCallbackPath}`", authConfig, StringComparison.Ordinal);
        Assert.Contains($"path: \"{callbackPath}\"", File.ReadAllText(routesPath), StringComparison.Ordinal);

        var developmentSettings = Path.Combine(SolutionRoot.FullPath, "src", "ArquitecturaBaseMultitenant.Api", "appsettings.Development.json");
        using var document = JsonDocument.Parse(File.ReadAllText(developmentSettings));
        var redirectUris = document.RootElement.GetProperty("Authentication").GetProperty("Clients")
            .GetProperty("Web").GetProperty("RedirectUris").EnumerateArray()
            .Select(uri => uri.GetString()).ToArray();
        var issuer = Assert.IsType<string>(document.RootElement.GetProperty("Authentication").GetProperty("Issuer").GetString());
        Assert.Equal("https://localtest.me:5174/", issuer);
        var origin = new Uri(issuer).GetLeftPart(UriPartial.Authority);
        Assert.Contains($"{origin}{callbackPath}", redirectUris);
        Assert.DoesNotContain($"{origin}/callback", redirectUris);
        var frontIssuerPath = Path.Combine(front, "src", "auth", "issuer.ts");
        Assert.Contains(issuer, File.ReadAllText(frontIssuerPath), StringComparison.Ordinal);
    }

    /// <summary>
    /// capas-y-flujo.md: CA1502 rompe el build con un método de producción más complejo que el umbral de
    /// <c>CodeMetricsConfig.txt</c>. El umbral nació en 50, el del método más complejo de ese día
    /// (<c>AssistantContractContributor.Describe</c>), y solo baja: subirlo, apagar la regla en otra sección del
    /// <c>.editorconfig</c> o suprimirla en el código es una decisión de arquitectura, no un arreglo.
    /// </summary>
    [Fact]
    public void Cyclomatic_complexity_ratchet_is_on_for_production_code_and_never_rises()
    {
        const int ceiling = 50;
        var thresholds = File.ReadAllLines(Path.Combine(SolutionRoot.FullPath, "CodeMetricsConfig.txt"))
            .Select(line => ComplexityThreshold().Match(line))
            .Where(match => match.Success)
            .Select(match => int.Parse(match.Groups["value"].Value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.InRange(Assert.Single(thresholds), 1, ceiling);

        var props = XDocument.Load(Path.Combine(SolutionRoot.FullPath, "Directory.Build.props"));
        Assert.Contains(props.Descendants("AdditionalFiles"),
            file => file.Attribute("Include")?.Value == "$(MSBuildThisFileDirectory)CodeMetricsConfig.txt");

        var sections = EditorConfigSections(File.ReadAllLines(Path.Combine(SolutionRoot.FullPath, ".editorconfig")));
        Assert.Contains("dotnet_diagnostic.CA1502.severity = warning", sections["[*.cs]"]);
        Assert.Equal(["[*.cs]", "[tests/**.cs]"],
            sections.Where(section => section.Value.Any(line => line.StartsWith("dotnet_diagnostic.CA1502", StringComparison.Ordinal)))
                .Select(section => section.Key).Order(StringComparer.Ordinal));

        var suppressed = new[] { "src", "tools" }
            .Select(folder => Path.Combine(SolutionRoot.FullPath, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(file => File.ReadAllText(file).Contains("CA1502", StringComparison.Ordinal))
            .Select(file => Path.GetRelativePath(SolutionRoot.FullPath, file));
        Assert.Empty(suppressed);
    }

    /// <summary>
    /// KAN-184: en Linux MSBuild entrega <c>%(RecursiveDir)</c> con <c>/</c> en lugar de <c>\</c>. Un <c>LogicalName</c>
    /// que reemplaza solo <c>\</c> empaqueta el recurso con barras y rompe su carga en CI y en servidores Linux.
    /// </summary>
    [Fact]
    public void Embedded_resource_logical_names_using_recursive_dir_normalize_both_path_separators()
    {
        var projects = Directory.EnumerateFiles(Path.Combine(SolutionRoot.FullPath, "src"), "*.csproj", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal);
        var checkedResources = 0;

        foreach (var project in projects)
        {
            var document = XDocument.Load(project);
            foreach (var resource in document.Descendants("EmbeddedResource"))
            {
                var logicalName = resource.Attribute("LogicalName")?.Value ?? resource.Element("LogicalName")?.Value;
                if (logicalName is null || !logicalName.Contains("%(RecursiveDir)", StringComparison.Ordinal))
                {
                    continue;
                }

                checkedResources++;
                Assert.True(
                    logicalName.Contains(".Replace('\\', '.')", StringComparison.Ordinal)
                    && logicalName.Contains(".Replace('/', '.')", StringComparison.Ordinal),
                    $"{Path.GetRelativePath(SolutionRoot.FullPath, project)}: LogicalName '{logicalName}' must normalize both '\\' and '/'.");
            }
        }

        Assert.True(checkedResources > 0, "Expected at least one EmbeddedResource using %(RecursiveDir).");
    }

    // Los comentarios no apagan nada. Las tres propiedades de NuGetAudit solo pueden repetir el valor que ya trae el SDK.
    private static List<string> NugetAuditWeakenings(string content) =>
        [.. AuditWeakening().Matches(XmlOrYamlComment().Replace(content, string.Empty)).Select(match => match.Value)];

    private static Dictionary<string, List<string>> EditorConfigSections(IEnumerable<string> lines)
    {
        var sections = new Dictionary<string, List<string>>(StringComparer.Ordinal) { [""] = [] };
        var current = sections[""];
        foreach (var line in lines.Select(line => line.Trim()))
        {
            if (line.StartsWith('['))
            {
                if (!sections.TryGetValue(line, out var existing))
                {
                    existing = [];
                    sections[line] = existing;
                }

                current = existing;
            }
            else if (line.Length > 0 && !line.StartsWith('#'))
            {
                current.Add(line);
            }
        }

        return sections;
    }

    // El front sigue en checkout v4.2.2: la suba a v7.0.1 fue solo del back.
    private static Dictionary<string, (string Sha, string Version)> FrontActionPins() =>
        new(ActionPins, StringComparer.Ordinal)
        {
            ["checkout"] = ("11bd71901bbe5b1630ceea73d27597364c9af683", "v4.2.2"),
        };

    [Fact]
    public void A_blank_line_inside_on_does_not_hide_a_trigger()
    {
        AssertRunsOnlyOnScheduleOrDemand("on:\n  schedule:\n    - cron: '0 6 * * 1'\n\n  workflow_dispatch:\n\njobs:\n");
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
            AssertRunsOnlyOnScheduleOrDemand("on:\n  schedule:\n    - cron: '0 6 * * 1'\n  workflow_dispatch:\n\n  pull_request:\n\njobs:\n"));
    }

    private static void AssertRunsOnlyOnScheduleOrDemand(string workflow)
    {
        // Los disparadores son las claves con dos espacios de sangría dentro de `on:`; un renglón vacío no cierra el bloque.
        var on = Regex.Match(workflow, @"^on:\r?\n(?<block>(?:(?:[ \t]+[^\r\n]*)?\r?\n)+)",
            RegexOptions.CultureInvariant | RegexOptions.Multiline);
        var triggers = Regex.Matches(on.Groups["block"].Value, @"^  (?<name>\w+):", RegexOptions.CultureInvariant | RegexOptions.Multiline)
            .Select(match => match.Groups["name"].Value);

        Assert.Equal(["schedule", "workflow_dispatch"], triggers);
    }

    private static void AssertActionPins(string workflow, IReadOnlyCollection<string> expectedActions,
        Dictionary<string, (string Sha, string Version)>? pins = null)
    {
        // Cada trabajo del CI usa sus acciones: la misma puede aparecer varias veces, siempre fijada al mismo commit.
        var matches = ActionReference().Matches(workflow);
        Assert.Equal(expectedActions.Order(StringComparer.Ordinal),
            matches.Select(match => match.Groups["action"].Value).Distinct().Order(StringComparer.Ordinal));
        foreach (Match match in matches)
        {
            var action = match.Groups["action"].Value;
            Assert.Contains(action, expectedActions);
            var expected = (pins ?? ActionPins)[action];
            Assert.Equal(expected.Sha, match.Groups["sha"].Value);
            Assert.Equal(expected.Version, match.Groups["version"].Value);
        }
    }

    [GeneratedRegex(@"\buses:\s+actions/(?<action>[\w-]+)@(?<sha>[^\s#]+)(?:\s+#\s+(?<version>v[\d.]+))?", RegexOptions.CultureInvariant)]
    private static partial Regex ActionReference();

    // Después del nombre va «=» o «:» (CLI o YAML) o el cierre de la etiqueta XML, con atributos como Condition o sin ellos.
    // Los avisos NU19xx cuentan solo en NoWarn o WarningsNotAsErrors: en WarningsAsErrors siguen siendo errores. El valor de un elemento XML puede ocupar varias líneas; el de un atributo, la CLI o YAML se lee hasta el fin del valor, y un bloque de YAML (`|` o `>`), en las líneas con más sangría que su clave.
    [GeneratedRegex(@"\bNuGetAudit\b(?:\s*[=:]|(?:\s[^<>]*)?>)\s*(?![""']?true\b)[^<\s]+|\bNuGetAuditLevel\b(?:\s*[=:]|(?:\s[^<>]*)?>)\s*(?![""']?low\b)[^<\s]+"
        + @"|\bNuGetAuditMode\b(?:\s*[=:]|(?:\s[^<>]*)?>)\s*(?![""']?all\b)[^<\s]+|\bTreatWarningsAsErrors\b(?:\s*[=:]|(?:\s[^<>]*)?>)\s*[""']?false\b"
        + @"|<(?:NoWarn|WarningsNotAsErrors)\b[^<>]*>[^<]*?\bNU19\d\d\b|\b(?:NoWarn|WarningsNotAsErrors)\b\s*[=:]\s*(?:""[^""<]*?|'[^'<]*?|[^\s<]*?)\bNU19\d\d\b|<auditSources\b"
        + @"|^(?<indent>[ \t]*)(?:NoWarn|WarningsNotAsErrors)[ \t]*:[ \t]*[|>][+-]?\d?[ \t]*(?:#[^\r\n]*)?\r?\n(?:\k<indent>[ \t][^\r\n]*\r?\n)*?\k<indent>[ \t][^\r\n]*?\bNU19\d\d\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex AuditWeakening();

    [GeneratedRegex(@"<!--.*?-->|^\s*#[^\r\n]*", RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.Multiline)]
    private static partial Regex XmlOrYamlComment();

    [GeneratedRegex(@"^\s*CA1502\s*:\s*(?<value>\d+)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex ComplexityThreshold();
}
