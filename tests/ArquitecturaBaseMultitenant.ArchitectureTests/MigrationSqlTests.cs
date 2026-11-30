using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// docs/guides/migracion.md:
/// <list type="bullet">
/// <item>Paso 4: el SQL de una migración va en una línea, sin <c>\r</c>, para que Windows y Linux generen el mismo SQL.</item>
/// <item>Desde el corte posterior a <c>20261130012201</c>: ninguna migración nueva bloquea tablas existentes con índices sin
/// <c>CONCURRENTLY</c>, restricciones sin <c>NOT VALID</c> + <c>VALIDATE CONSTRAINT</c> ni DDL transaccional sin
/// <c>SET LOCAL lock_timeout</c>.</item>
/// </list>
/// </summary>
public sealed partial class MigrationSqlTests
{
    private static readonly string MigrationsPath = Path.Combine(SolutionRoot.FullPath, "src",
        "ArquitecturaBaseMultitenant.Infrastructure", "Persistence", "Migrations");

    // La regla de una línea nació con InvitationWhatsAppConsent (2026-11-09); lo de antes ya corrió en todas las bases.
    private const string RuleSince = "20261109003140";

    // KAN-33: las migraciones históricas ya cerradas y 20261130012201_FormCatalogItemValueType quedan exentas;
    // toda migración con prefijo estrictamente posterior debe cumplir las reglas sin bloqueos.
    internal const string NonBlockingCutoff = "20261130012201";

    private static readonly TimeSpan MaxLockTimeout = TimeSpan.FromSeconds(30);

    // Anteriores a Migration_sql_is_one_line, de otras etapas, con su SQL ya aplicado: no se reescriben.
    private static readonly string[] Earlier =
    [
        "20261124185047_IdentityDataRetention.cs",
        "20261125053404_AssistantProviderIssue.cs",
        "20261125153522_SettingsRules.cs",
    ];

    [Fact]
    public void Migration_sql_is_one_line()
    {
        var multiline = Directory.EnumerateFiles(MigrationsPath, "*.cs")
            .Select(Path.GetFileName)
            .Where(name => name is not null && !name.EndsWith(".Designer.cs", StringComparison.Ordinal)
                && TimestampedMigration().IsMatch(name) && string.CompareOrdinal(name, RuleSince) >= 0
                && !Earlier.Contains(name, StringComparer.Ordinal))
            .SelectMany(name => RawSql().Matches(File.ReadAllText(Path.Combine(MigrationsPath, name!)))
                .Where(match => match.Groups["sql"].Value.Trim().Contains('\n', StringComparison.Ordinal))
                .Select(match => $"{name}: {match.Groups["sql"].Value.Trim().Split('\n')[0].Trim()}…"))
            .ToArray();

        Assert.Empty(multiline);
    }

    [Fact]
    public void Migrations_after_cutoff_use_non_blocking_ddl_and_lock_timeout()
    {
        var violations = Directory.EnumerateFiles(MigrationsPath, "*.cs")
            .Select(Path.GetFileName)
            .Where(name => name is not null && IsSubjectToSafetyRules(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .SelectMany(name => FindSafetyViolations(name!, File.ReadAllText(Path.Combine(MigrationsPath, name!))))
            .ToArray();

        Assert.Empty(violations);
    }

    [Theory]
    [InlineData("20261130012201_FormCatalogItemValueType.cs", false)]
    [InlineData("20261129182125_WhatsAppChatIndexes.cs", false)]
    [InlineData("20261130012201_FormCatalogItemValueType.Designer.cs", false)]
    [InlineData("20261130012202_NextMigration.cs", true)]
    [InlineData("20261201090000_OutboxRetention.cs", true)]
    public void Safety_cutoff_exempts_through_20261130012201_and_protects_later_migrations(string fileName, bool expected) =>
        Assert.Equal(expected, IsSubjectToSafetyRules(fileName));

    [Theory]
    [InlineData("20261128210643_OutboxRotationIndex.cs")]
    [InlineData("20261129182125_WhatsAppChatIndexes.cs")]
    public void Safety_validator_accepts_reference_concurrent_index_migrations(string fileName)
    {
        var source = File.ReadAllText(Path.Combine(MigrationsPath, fileName));

        Assert.Empty(FindSafetyViolations(fileName, source));
    }

    [Fact]
    public void Safety_validator_accepts_new_table_and_two_step_constraints_with_lock_timeout()
    {
        const string validSource = """"
            using Microsoft.EntityFrameworkCore.Migrations;

            public partial class ValidExample : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.CreateTable(
                        name: "NewItems",
                        schema: "tenant",
                        columns: table => new { Id = table.Column<Guid>(nullable: false) });

                    migrationBuilder.CreateIndex(
                        name: "IX_NewItems_Id",
                        schema: "tenant",
                        table: "NewItems",
                        column: "Id");

                    migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
                    migrationBuilder.AddColumn<string>(
                        name: "Notes",
                        schema: "tenant",
                        table: "ExistingItems",
                        type: "text",
                        nullable: true);
                    migrationBuilder.Sql("""ALTER TABLE tenant."ExistingItems" ADD CONSTRAINT "CK_ExistingItems_Notes" CHECK ("Notes" <> '') NOT VALID;""");
                    migrationBuilder.Sql("""ALTER TABLE tenant."ExistingItems" VALIDATE CONSTRAINT "CK_ExistingItems_Notes";""", suppressTransaction: true);
                    migrationBuilder.Sql("""ALTER TABLE tenant."ExistingItems" ADD CONSTRAINT "FK_ExistingItems_Parent" FOREIGN KEY ("ParentId") REFERENCES tenant."ParentItems" ("Id") ON DELETE RESTRICT NOT VALID;""");
                    migrationBuilder.Sql("""ALTER TABLE tenant."ExistingItems" VALIDATE CONSTRAINT "FK_ExistingItems_Parent";""", suppressTransaction: true);
                    migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_ExistingItems_Notes";""", suppressTransaction: true);
                    migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_ExistingItems_Notes" ON tenant."ExistingItems" ("Notes");""", suppressTransaction: true);
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_ExistingItems_Notes";""", suppressTransaction: true);
                    migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
                    migrationBuilder.DropForeignKey(name: "FK_ExistingItems_Parent", schema: "tenant", table: "ExistingItems");
                    migrationBuilder.DropCheckConstraint(name: "CK_ExistingItems_Notes", schema: "tenant", table: "ExistingItems");
                    migrationBuilder.DropColumn(name: "Notes", schema: "tenant", table: "ExistingItems");
                    migrationBuilder.DropTable(name: "NewItems", schema: "tenant");
                }
            }
            """";

        Assert.Empty(FindSafetyViolations("20261201000000_ValidExample.cs", validSource));
    }

    [Fact]
    public void Safety_validator_rejects_blocking_index_operations_on_existing_tables()
    {
        const string blockingCreateIndex = """
            using Microsoft.EntityFrameworkCore.Migrations;

            public partial class BadIndex : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
                    migrationBuilder.CreateIndex(
                        name: "IX_Users_Tag",
                        schema: "identity",
                        table: "AspNetUsers",
                        column: "Tag");
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.DropIndex(
                        name: "IX_Users_Tag",
                        schema: "identity",
                        table: "AspNetUsers");
                }
            }
            """;

        var violations = FindSafetyViolations("20261201000000_BadIndex.cs", blockingCreateIndex);

        Assert.Contains(violations, message => message.Contains("(Up)", StringComparison.Ordinal) && message.Contains("CreateIndex", StringComparison.Ordinal));
        Assert.Contains(violations, message => message.Contains("(Down)", StringComparison.Ordinal) && message.Contains("DropIndex", StringComparison.Ordinal));
    }

    [Fact]
    public void Safety_validator_rejects_concurrent_sql_mistakes()
    {
        const string badConcurrentSql = """
            using Microsoft.EntityFrameworkCore.Migrations;

            public partial class BadConcurrentSql : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("CREATE INDEX \"IX_A\" ON tenant.\"Orders\" (\"Id\");");
                    migrationBuilder.Sql("CREATE INDEX CONCURRENTLY \"IX_B\" ON tenant.\"Orders\" (\"Id\");");
                    migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS tenant.\"IX_C\"; CREATE INDEX CONCURRENTLY \"IX_C\" ON tenant.\"Orders\" (\"Id\");", suppressTransaction: true);
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("DROP INDEX tenant.\"IX_B\";");
                }
            }
            """;

        var violations = FindSafetyViolations("20261201000000_BadConcurrentSql.cs", badConcurrentSql);

        Assert.Contains(violations, message => message.Contains("IX_A", StringComparison.Ordinal) && message.Contains("CONCURRENTLY", StringComparison.Ordinal));
        Assert.Contains(violations, message => message.Contains("IX_B", StringComparison.Ordinal) && message.Contains("suppressTransaction: true", StringComparison.Ordinal));
        Assert.Contains(violations, message => message.Contains("IX_B", StringComparison.Ordinal) && message.Contains("DROP INDEX CONCURRENTLY IF EXISTS", StringComparison.Ordinal));
        Assert.Contains(violations, message => message.Contains("única sentencia", StringComparison.Ordinal));
        Assert.Contains(violations, message => message.Contains("(Down)", StringComparison.Ordinal) && message.Contains("DROP INDEX", StringComparison.Ordinal));
    }

    [Fact]
    public void Safety_validator_rejects_blocking_foreign_keys_and_check_constraints()
    {
        const string badConstraints = """"
            using Microsoft.EntityFrameworkCore.Migrations;

            public partial class BadConstraints : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
                    migrationBuilder.AddForeignKey(
                        name: "FK_Orders_Users",
                        schema: "tenant",
                        table: "Orders",
                        column: "UserId",
                        principalSchema: "identity",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id");
                    migrationBuilder.AddCheckConstraint(
                        name: "CK_Orders_Total",
                        schema: "tenant",
                        table: "Orders",
                        sql: "\"Total\" >= 0");
                    migrationBuilder.Sql("""ALTER TABLE tenant."Orders" ADD CONSTRAINT "CK_Orders_Direct" CHECK ("Total" > 0);""");
                    migrationBuilder.Sql("""ALTER TABLE tenant."Orders" ADD CONSTRAINT "FK_Orders_MissingValidate" FOREIGN KEY ("UserId") REFERENCES identity."AspNetUsers" ("Id") NOT VALID;""");
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                }
            }
            """";

        var violations = FindSafetyViolations("20261201000000_BadConstraints.cs", badConstraints);

        Assert.Contains(violations, message => message.Contains("AddForeignKey", StringComparison.Ordinal));
        Assert.Contains(violations, message => message.Contains("AddCheckConstraint", StringComparison.Ordinal));
        Assert.Contains(violations, message => message.Contains("CK_Orders_Direct", StringComparison.Ordinal) && message.Contains("NOT VALID", StringComparison.Ordinal));
        Assert.Contains(violations, message => message.Contains("FK_Orders_MissingValidate", StringComparison.Ordinal) && message.Contains("VALIDATE CONSTRAINT", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""migrationBuilder.AddColumn<string>("Tag", "Orders", schema: "tenant");""", "lock_timeout")]
    [InlineData("""migrationBuilder.AddColumn<string>("Tag", "Orders", schema: "tenant"); migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");""", "antes")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '0';"); migrationBuilder.AddColumn<string>("Tag", "Orders", schema: "tenant");""", "inválido")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';", suppressTransaction: true); migrationBuilder.AddColumn<string>("Tag", "Orders", schema: "tenant");""", "suppressTransaction")]
    public void Safety_validator_enforces_valid_lock_timeout_before_transactional_ddl(string upBody, string expectedFragment)
    {
        var source = $$"""
            using Microsoft.EntityFrameworkCore.Migrations;

            public partial class BadLockTimeout : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    {{upBody}}
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                }
            }
            """;

        var violations = FindSafetyViolations("20261201000000_BadLockTimeout.cs", source);

        Assert.Contains(violations, message => message.Contains(expectedFragment, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSubjectToSafetyRules(string fileName)
    {
        if (fileName.EndsWith(".Designer.cs", StringComparison.Ordinal))
        {
            return false;
        }

        var match = TimestampedMigration().Match(fileName);
        return match.Success && string.CompareOrdinal(match.Groups["ts"].Value, NonBlockingCutoff) > 0;
    }

    internal static IReadOnlyList<string> FindSafetyViolations(string fileName, string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        var migrations = root.DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .Where(type => type.BaseList?.Types.Any(baseType => baseType.ToString().EndsWith("Migration", StringComparison.Ordinal)) == true)
            .ToArray();
        if (migrations.Length == 0)
        {
            return [];
        }

        var violations = new List<string>();
        foreach (var migration in migrations)
        {
            var constants = CollectStringConstants(migration);
            var up = FindMethod(migration, "Up");
            var createdInUp = up is null ? new HashSet<TableRef>() : CollectCreatedTables(up, constants);

            if (up is not null)
            {
                AnalyzeMethod(fileName, "Up", up, constants, introducedByUp: [], violations);
            }

            var down = FindMethod(migration, "Down");
            if (down is not null)
            {
                AnalyzeMethod(fileName, "Down", down, constants, createdInUp, violations);
            }
        }

        return violations;
    }

    private static MethodDeclarationSyntax? FindMethod(ClassDeclarationSyntax migration, string methodName) =>
        migration.Members.OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(method => method.Identifier.ValueText == methodName);

    private static Dictionary<string, string> CollectStringConstants(ClassDeclarationSyntax migration)
    {
        var constants = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in migration.Members.OfType<FieldDeclarationSyntax>())
        {
            if (!field.Modifiers.Any(SyntaxKind.ConstKeyword))
            {
                continue;
            }

            foreach (var variable in field.Declaration.Variables)
            {
                if (variable.Initializer?.Value is { } expr && TryEvaluateString(expr, constants, out var value))
                {
                    constants[variable.Identifier.ValueText] = value;
                }
            }
        }

        return constants;
    }

    private static HashSet<TableRef> CollectCreatedTables(
        MethodDeclarationSyntax method,
        IReadOnlyDictionary<string, string> classConstants)
    {
        var localConstants = MergeLocalConstants(method, classConstants);
        var created = new HashSet<TableRef>();
        foreach (var invocation in BuilderInvocations(method))
        {
            if (MethodName(invocation) == "CreateTable" && TryReadTable(invocation, localConstants, 0, "name", "schema", out var table))
            {
                created.Add(table);
            }
        }

        return created;
    }

    private static void AnalyzeMethod(
        string fileName,
        string methodName,
        MethodDeclarationSyntax method,
        IReadOnlyDictionary<string, string> classConstants,
        HashSet<TableRef> introducedByUp,
        List<string> violations)
    {
        var constants = MergeLocalConstants(method, classConstants);
        var createdTables = new HashSet<TableRef>();
        var droppedTables = new HashSet<TableRef>();
        var droppedIndexesConcurrently = new HashSet<string>(StringComparer.Ordinal);
        var pendingConstraints = new Dictionary<ConstraintKey, string>();

        int? lockTimeoutOrder = null;
        int? firstExistingTableDdlOrder = null;
        var order = 0;

        foreach (var invocation in BuilderInvocations(method))
        {
            order++;
            var name = MethodName(invocation);
            if (name is null)
            {
                continue;
            }

            switch (name)
            {
                case "CreateTable":
                    if (TryReadTable(invocation, constants, 0, "name", "schema", out var created))
                    {
                        createdTables.Add(created);
                    }
                    break;

                case "DropTable":
                    if (TryReadTable(invocation, constants, 0, "name", "schema", out var dropped))
                    {
                        droppedTables.Add(dropped);
                        if (!createdTables.Contains(dropped) && !(methodName == "Down" && introducedByUp.Contains(dropped)))
                        {
                            firstExistingTableDdlOrder ??= order;
                        }
                    }
                    else
                    {
                        firstExistingTableDdlOrder ??= order;
                    }
                    break;

                case "CreateIndex":
                    CheckCreateIndexCall(fileName, methodName, invocation, constants, createdTables, violations);
                    if (!TryReadTable(invocation, constants, 1, "table", "schema", out var idxTable) || !createdTables.Contains(idxTable))
                    {
                        firstExistingTableDdlOrder ??= order;
                    }
                    break;

                case "DropIndex":
                    CheckDropIndexCall(fileName, methodName, invocation, constants, createdTables, droppedTables, violations);
                    if (!TryReadTable(invocation, constants, 1, "table", "schema", out var dropIdxTable)
                        || (!createdTables.Contains(dropIdxTable) && !(methodName == "Down" && introducedByUp.Contains(dropIdxTable))))
                    {
                        firstExistingTableDdlOrder ??= order;
                    }
                    break;

                case "AddForeignKey":
                    CheckAddConstraintCall(fileName, methodName, "AddForeignKey", invocation, constants, createdTables, violations);
                    firstExistingTableDdlOrder ??= order;
                    break;

                case "AddCheckConstraint":
                    CheckAddConstraintCall(fileName, methodName, "AddCheckConstraint", invocation, constants, createdTables, violations);
                    firstExistingTableDdlOrder ??= order;
                    break;

                case "Sql":
                    InspectSqlCall(
                        fileName,
                        methodName,
                        invocation,
                        constants,
                        ref order,
                        createdTables,
                        introducedByUp,
                        droppedIndexesConcurrently,
                        pendingConstraints,
                        ref lockTimeoutOrder,
                        ref firstExistingTableDdlOrder,
                        violations);
                    break;

                default:
                    if (IsExistingTableDdlMethod(name) && !TargetsOnlyCreatedTable(name, invocation, constants, createdTables))
                    {
                        firstExistingTableDdlOrder ??= order;
                    }
                    break;
            }
        }

        foreach (var (_, pendingDescription) in pendingConstraints)
        {
            violations.Add($"{fileName} ({methodName}): {pendingDescription} requiere un paso posterior VALIDATE CONSTRAINT.");
        }

        if (firstExistingTableDdlOrder is { } ddlOrder)
        {
            if (lockTimeoutOrder is null)
            {
                violations.Add($"{fileName} ({methodName}): ejecuta DDL transaccional sobre tablas existentes sin fijar SET LOCAL lock_timeout.");
            }
            else if (lockTimeoutOrder.Value > ddlOrder)
            {
                violations.Add($"{fileName} ({methodName}): SET LOCAL lock_timeout debe ir antes del primer DDL transaccional sobre tablas existentes.");
            }
        }
    }

    private static void CheckCreateIndexCall(
        string fileName,
        string methodName,
        InvocationExpressionSyntax invocation,
        IReadOnlyDictionary<string, string> constants,
        HashSet<TableRef> createdTables,
        List<string> violations)
    {
        if (TryReadTable(invocation, constants, 1, "table", "schema", out var table) && createdTables.Contains(table))
        {
            return;
        }

        var indexName = TryReadStringArg(invocation, constants, 0, "name") ?? "<sin nombre>";
        violations.Add($"{fileName} ({methodName}): CreateIndex '{indexName}' sobre tabla existente debe usar Sql(\"DROP INDEX CONCURRENTLY IF EXISTS ...\") + Sql(\"CREATE INDEX CONCURRENTLY ...\", suppressTransaction: true).");
    }

    private static void CheckDropIndexCall(
        string fileName,
        string methodName,
        InvocationExpressionSyntax invocation,
        IReadOnlyDictionary<string, string> constants,
        HashSet<TableRef> createdTables,
        HashSet<TableRef> droppedTables,
        List<string> violations)
    {
        if (TryReadTable(invocation, constants, 1, "table", "schema", out var table)
            && (createdTables.Contains(table) || droppedTables.Contains(table)))
        {
            return;
        }

        var indexName = TryReadStringArg(invocation, constants, 0, "name") ?? "<sin nombre>";
        violations.Add($"{fileName} ({methodName}): DropIndex '{indexName}' sobre tabla existente debe usar Sql(\"DROP INDEX CONCURRENTLY IF EXISTS ...\", suppressTransaction: true).");
    }

    private static void CheckAddConstraintCall(
        string fileName,
        string methodName,
        string operation,
        InvocationExpressionSyntax invocation,
        IReadOnlyDictionary<string, string> constants,
        HashSet<TableRef> createdTables,
        List<string> violations)
    {
        if (TryReadTable(invocation, constants, 1, "table", "schema", out var table) && createdTables.Contains(table))
        {
            return;
        }

        var constraintName = TryReadStringArg(invocation, constants, 0, "name") ?? "<sin nombre>";
        violations.Add($"{fileName} ({methodName}): {operation} '{constraintName}' sobre tabla existente debe reemplazarse por SQL en dos pasos (ADD CONSTRAINT ... NOT VALID + VALIDATE CONSTRAINT).");
    }

    private static void InspectSqlCall(
        string fileName,
        string methodName,
        InvocationExpressionSyntax invocation,
        IReadOnlyDictionary<string, string> constants,
        ref int order,
        HashSet<TableRef> createdTables,
        HashSet<TableRef> introducedByUp,
        HashSet<string> droppedIndexesConcurrently,
        Dictionary<ConstraintKey, string> pendingConstraints,
        ref int? lockTimeoutOrder,
        ref int? firstExistingTableDdlOrder,
        List<string> violations)
    {
        if (!TryReadStringArg(invocation, constants, 0, "sql", out var rawSql))
        {
            return;
        }

        var suppressTransaction = IsSuppressTransactionTrue(invocation);
        var sql = StripSqlComments(rawSql);

        InspectIndexSql(fileName, methodName, sql, suppressTransaction, createdTables, droppedIndexesConcurrently, violations);
        InspectConstraintSql(fileName, methodName, sql, createdTables, pendingConstraints, violations);

        foreach (var statement in SplitStatements(sql))
        {
            order++;
            InspectLockTimeoutSql(fileName, methodName, statement, suppressTransaction, order, ref lockTimeoutOrder, violations);

            if (!suppressTransaction && SqlTouchesExistingTableDdl(statement, methodName, createdTables, introducedByUp))
            {
                firstExistingTableDdlOrder ??= order;
            }
        }
    }

    private static void InspectLockTimeoutSql(
        string fileName,
        string methodName,
        string sql,
        bool suppressTransaction,
        int order,
        ref int? lockTimeoutOrder,
        List<string> violations)
    {
        var setLocalMatch = SetLocalLockTimeout().Match(sql);
        if (!setLocalMatch.Success)
        {
            return;
        }

        if (suppressTransaction)
        {
            violations.Add($"{fileName} ({methodName}): SET LOCAL lock_timeout no aplica con suppressTransaction: true; usalo en DDL transaccional o SET lock_timeout fuera de transacción.");
            return;
        }

        var rawValue = setLocalMatch.Groups["val"].Value.Trim('\'', '"', ' ');
        if (!IsValidBoundedTimeout(rawValue))
        {
            violations.Add($"{fileName} ({methodName}): SET LOCAL lock_timeout inválido o sin tope ('{rawValue}'); fijá un límite positivo acotado (por ej. '5s').");
            return;
        }

        lockTimeoutOrder ??= order;
    }

    private static void InspectIndexSql(
        string fileName,
        string methodName,
        string sql,
        bool suppressTransaction,
        HashSet<TableRef> createdTables,
        HashSet<string> droppedIndexesConcurrently,
        List<string> violations)
    {
        if (suppressTransaction && sql.Contains("CONCURRENTLY", StringComparison.OrdinalIgnoreCase) && HasMultipleSqlStatements(sql))
        {
            violations.Add($"{fileName} ({methodName}): una llamada Sql con CONCURRENTLY y suppressTransaction: true debe ejecutar una única sentencia SQL.");
        }

        foreach (Match match in DropIndexSql().Matches(sql))
        {
            var concurrent = match.Groups["conc"].Success;
            var indexKey = NormalizeIndexKey(match.Groups["schema"].Value, match.Groups["idx"].Value);
            if (!concurrent || !suppressTransaction)
            {
                violations.Add($"{fileName} ({methodName}): DROP INDEX '{indexKey}' en SQL debe usar DROP INDEX CONCURRENTLY IF EXISTS con suppressTransaction: true.");
                continue;
            }

            if (match.Groups["ifExists"].Success)
            {
                droppedIndexesConcurrently.Add(indexKey);
            }
        }

        foreach (Match match in CreateIndexSql().Matches(sql))
        {
            var table = new TableRef(NormalizeIdentifier(match.Groups["schema"].Value), NormalizeIdentifier(match.Groups["table"].Value));
            var concurrent = match.Groups["conc"].Success;
            var indexName = NormalizeIdentifier(match.Groups["idx"].Value);
            var indexKey = NormalizeIndexKey(match.Groups["schema"].Value, indexName);

            if (concurrent && !suppressTransaction)
            {
                violations.Add($"{fileName} ({methodName}): CREATE INDEX CONCURRENTLY '{indexName}' requiere suppressTransaction: true.");
            }

            if (createdTables.Contains(table))
            {
                continue;
            }

            if (!concurrent)
            {
                violations.Add($"{fileName} ({methodName}): CREATE INDEX '{indexName}' sobre tabla existente '{table}' requiere CONCURRENTLY.");
            }

            if (!suppressTransaction)
            {
                violations.Add($"{fileName} ({methodName}): CREATE INDEX '{indexName}' sobre tabla existente '{table}' requiere suppressTransaction: true.");
            }

            if (!droppedIndexesConcurrently.Contains(indexKey) && !droppedIndexesConcurrently.Contains(indexName))
            {
                violations.Add($"{fileName} ({methodName}): CREATE INDEX CONCURRENTLY '{indexName}' requiere un DROP INDEX CONCURRENTLY IF EXISTS previo para reintentos seguros.");
            }
        }
    }

    private static void InspectConstraintSql(
        string fileName,
        string methodName,
        string sql,
        HashSet<TableRef> createdTables,
        Dictionary<ConstraintKey, string> pendingConstraints,
        List<string> violations)
    {
        foreach (var statement in SplitStatements(sql))
        {
            var addMatches = AddConstraintSql().Matches(statement);
            for (var index = 0; index < addMatches.Count; index++)
            {
                var addMatch = addMatches[index];
                var table = new TableRef(NormalizeIdentifier(addMatch.Groups["schema"].Value), NormalizeIdentifier(addMatch.Groups["table"].Value));
                if (createdTables.Contains(table))
                {
                    continue;
                }

                var clauseEnd = index + 1 < addMatches.Count ? addMatches[index + 1].Index : statement.Length;
                var clause = statement[addMatch.Index..clauseEnd];
                var constraintName = NormalizeIdentifier(addMatch.Groups["cname"].Value);
                var displayName = string.IsNullOrEmpty(constraintName) ? "<sin nombre>" : constraintName;
                if (!NotValidClause().IsMatch(clause))
                {
                    violations.Add($"{fileName} ({methodName}): restricción '{displayName}' sobre tabla existente '{table}' debe agregarse con NOT VALID.");
                }
                else if (string.IsNullOrEmpty(constraintName))
                {
                    violations.Add($"{fileName} ({methodName}): restricción NOT VALID sobre tabla existente '{table}' debe declarar CONSTRAINT \"Nombre\" para su VALIDATE CONSTRAINT.");
                }
                else
                {
                    var key = new ConstraintKey(table, constraintName);
                    pendingConstraints[key] = $"restricción '{constraintName}' sobre '{table}'";
                }
            }

            var validateMatch = ValidateConstraintSql().Match(statement);
            if (validateMatch.Success)
            {
                var table = new TableRef(NormalizeIdentifier(validateMatch.Groups["schema"].Value), NormalizeIdentifier(validateMatch.Groups["table"].Value));
                var constraintName = NormalizeIdentifier(validateMatch.Groups["cname"].Value);
                pendingConstraints.Remove(new ConstraintKey(table, constraintName));
            }
        }
    }

    private static bool SqlTouchesExistingTableDdl(
        string sql,
        string methodName,
        HashSet<TableRef> createdTables,
        HashSet<TableRef> introducedByUp)
    {
        foreach (var statement in SplitStatements(sql))
        {
            var alterMatch = AlterTableTarget().Match(statement);
            if (alterMatch.Success)
            {
                var table = new TableRef(NormalizeIdentifier(alterMatch.Groups["schema"].Value), NormalizeIdentifier(alterMatch.Groups["table"].Value));
                if (!createdTables.Contains(table) && !ValidateConstraintSql().IsMatch(statement))
                {
                    return true;
                }
            }

            var dropTableMatch = DropTableTarget().Match(statement);
            if (dropTableMatch.Success)
            {
                var table = new TableRef(NormalizeIdentifier(dropTableMatch.Groups["schema"].Value), NormalizeIdentifier(dropTableMatch.Groups["table"].Value));
                if (!createdTables.Contains(table) && !(methodName == "Down" && introducedByUp.Contains(table)))
                {
                    return true;
                }
            }

            var triggerOrLockMatch = TriggerPolicyOrLockTarget().Match(statement);
            if (triggerOrLockMatch.Success)
            {
                var table = new TableRef(NormalizeIdentifier(triggerOrLockMatch.Groups["schema"].Value), NormalizeIdentifier(triggerOrLockMatch.Groups["table"].Value));
                if (!createdTables.Contains(table))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsExistingTableDdlMethod(string name) =>
        name is "AddColumn" or "DropColumn" or "AlterColumn" or "RenameColumn" or "RenameTable"
            or "AddPrimaryKey" or "DropPrimaryKey" or "AddUniqueConstraint" or "DropUniqueConstraint"
            or "DropForeignKey" or "DropCheckConstraint";

    private static bool TargetsOnlyCreatedTable(
        string methodName,
        InvocationExpressionSyntax invocation,
        IReadOnlyDictionary<string, string> constants,
        HashSet<TableRef> createdTables)
    {
        if (methodName == "RenameTable")
        {
            return false;
        }

        return TryReadTable(invocation, constants, 1, "table", "schema", out var table)
            && createdTables.Contains(table);
    }

    private static IEnumerable<InvocationExpressionSyntax> BuilderInvocations(MethodDeclarationSyntax method)
    {
        var builderName = method.ParameterList.Parameters.FirstOrDefault()?.Identifier.ValueText ?? "migrationBuilder";
        return method.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(invocation => invocation.Expression is MemberAccessExpressionSyntax access
                && access.Expression is IdentifierNameSyntax target
                && target.Identifier.ValueText == builderName);
    }

    private static string? MethodName(InvocationExpressionSyntax invocation) =>
        (invocation.Expression as MemberAccessExpressionSyntax)?.Name.Identifier.ValueText;

    private static Dictionary<string, string> MergeLocalConstants(
        MethodDeclarationSyntax method,
        IReadOnlyDictionary<string, string> classConstants)
    {
        var merged = new Dictionary<string, string>(classConstants, StringComparer.Ordinal);
        foreach (var declaration in method.DescendantNodes().OfType<LocalDeclarationStatementSyntax>())
        {
            if (!declaration.IsConst)
            {
                continue;
            }

            foreach (var variable in declaration.Declaration.Variables)
            {
                if (variable.Initializer?.Value is { } expr && TryEvaluateString(expr, merged, out var value))
                {
                    merged[variable.Identifier.ValueText] = value;
                }
            }
        }

        return merged;
    }

    private static bool TryReadTable(
        InvocationExpressionSyntax invocation,
        IReadOnlyDictionary<string, string> constants,
        int defaultTablePosition,
        string tableParamName,
        string schemaParamName,
        out TableRef table)
    {
        var tableName = TryReadStringArg(invocation, constants, defaultTablePosition, tableParamName);
        if (string.IsNullOrWhiteSpace(tableName))
        {
            table = default;
            return false;
        }

        var schemaName = TryReadStringArg(invocation, constants, -1, schemaParamName);
        table = new TableRef(NormalizeIdentifier(schemaName), NormalizeIdentifier(tableName));
        return true;
    }

    private static string? TryReadStringArg(
        InvocationExpressionSyntax invocation,
        IReadOnlyDictionary<string, string> constants,
        int positionalIndex,
        string paramName) =>
        TryReadStringArg(invocation, constants, positionalIndex, paramName, out var value) ? value : null;

    private static bool TryReadStringArg(
        InvocationExpressionSyntax invocation,
        IReadOnlyDictionary<string, string> constants,
        int positionalIndex,
        string paramName,
        out string value)
    {
        var args = invocation.ArgumentList.Arguments;
        var named = args.FirstOrDefault(arg => arg.NameColon?.Name.Identifier.ValueText == paramName);
        if (named is not null)
        {
            return TryEvaluateString(named.Expression, constants, out value);
        }

        if (positionalIndex >= 0 && positionalIndex < args.Count && args[positionalIndex].NameColon is null)
        {
            return TryEvaluateString(args[positionalIndex].Expression, constants, out value);
        }

        value = string.Empty;
        return false;
    }

    private static bool TryEvaluateString(
        ExpressionSyntax expression,
        IReadOnlyDictionary<string, string> constants,
        out string value)
    {
        switch (expression)
        {
            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                value = literal.Token.ValueText;
                return true;
            case IdentifierNameSyntax identifier when constants.TryGetValue(identifier.Identifier.ValueText, out var constant):
                value = constant;
                return true;
            case BinaryExpressionSyntax add when add.IsKind(SyntaxKind.AddExpression)
                && TryEvaluateString(add.Left, constants, out var left)
                && TryEvaluateString(add.Right, constants, out var right):
                value = left + right;
                return true;
            case InterpolatedStringExpressionSyntax interpolated:
                value = string.Concat(interpolated.Contents.Select(part => part switch
                {
                    InterpolatedStringTextSyntax text => text.TextToken.ValueText,
                    _ => "__param__",
                }));
                return true;
            default:
                value = string.Empty;
                return false;
        }
    }

    private static bool IsSuppressTransactionTrue(InvocationExpressionSyntax invocation)
    {
        var args = invocation.ArgumentList.Arguments;
        var arg = args.FirstOrDefault(item => item.NameColon?.Name.Identifier.ValueText == "suppressTransaction")
            ?? (args.Count > 1 && args[1].NameColon is null ? args[1] : null);
        return arg?.Expression.IsKind(SyntaxKind.TrueLiteralExpression) == true;
    }

    private static bool IsValidBoundedTimeout(string rawValue)
    {
        var match = TimeoutValue().Match(rawValue.Trim());
        if (!match.Success)
        {
            return false;
        }

        var amount = long.Parse(match.Groups["num"].Value, NumberStyles.None, CultureInfo.InvariantCulture);
        if (amount <= 0)
        {
            return false;
        }

        var duration = match.Groups["unit"].Value.ToLowerInvariant() switch
        {
            "ms" or "" => TimeSpan.FromMilliseconds(amount),
            "s" => TimeSpan.FromSeconds(amount),
            "min" => TimeSpan.FromMinutes(amount),
            _ => TimeSpan.MaxValue,
        };
        return duration > TimeSpan.Zero && duration <= MaxLockTimeout;
    }

    private static string StripSqlComments(string sql) =>
        SqlComment().Replace(sql, " ");

    private static bool HasMultipleSqlStatements(string sql) =>
        SplitStatements(sql).Length > 1;

    private static string[] SplitStatements(string sql) =>
        sql.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string NormalizeIdentifier(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().Trim('"');

    private static string NormalizeIndexKey(string schema, string index)
    {
        var s = NormalizeIdentifier(schema);
        var i = NormalizeIdentifier(index);
        return string.IsNullOrEmpty(s) ? i : $"{s}.{i}";
    }

    private readonly record struct TableRef(string Schema, string Table)
    {
        public override string ToString() => string.IsNullOrEmpty(Schema) ? Table : $"{Schema}.{Table}";
    }

    private readonly record struct ConstraintKey(TableRef Table, string Name);

    [GeneratedRegex(@"^(?<ts>\d{14})_\w+\.cs$")]
    private static partial Regex TimestampedMigration();

    [GeneratedRegex(@"Sql\(\s*""{3}(?<sql>.*?)""{3}", RegexOptions.Singleline)]
    private static partial Regex RawSql();

    [GeneratedRegex(@"/\*.*?\*/|--[^\r\n]*", RegexOptions.Singleline)]
    private static partial Regex SqlComment();

    [GeneratedRegex(@"\bSET\s+LOCAL\s+lock_timeout\s*(?:=|\bTO\b)\s*(?<val>'[^']*'|\d+\w*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SetLocalLockTimeout();

    [GeneratedRegex(@"^(?<num>\d+)(?<unit>ms|s|min)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TimeoutValue();

    [GeneratedRegex(@"\bDROP\s+INDEX\s+(?<conc>CONCURRENTLY\s+)?(?<ifExists>IF\s+EXISTS\s+)?(?:(?<schema>""[^""]+""|\w+)\.)?(?<idx>""[^""]+""|\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DropIndexSql();

    [GeneratedRegex(@"\bCREATE\s+(?:UNIQUE\s+)?INDEX\s+(?<conc>CONCURRENTLY\s+)?(?:IF\s+NOT\s+EXISTS\s+)?(?<idx>""[^""]+""|\w+)\s+ON\s+(?:(?<schema>""[^""]+""|\w+)\.)?(?<table>""[^""]+""|\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateIndexSql();

    [GeneratedRegex(@"\bALTER\s+TABLE\s+(?:ONLY\s+)?(?:(?<schema>""[^""]+""|\w+)\.)?(?<table>""[^""]+""|\w+)\s+ADD\s+(?:CONSTRAINT\s+(?<cname>""[^""]+""|\w+)\s+)?(?:FOREIGN\s+KEY|CHECK)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AddConstraintSql();

    [GeneratedRegex(@"\bNOT\s+VALID\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotValidClause();

    [GeneratedRegex(@"\bALTER\s+TABLE\s+(?:ONLY\s+)?(?:(?<schema>""[^""]+""|\w+)\.)?(?<table>""[^""]+""|\w+)\s+VALIDATE\s+CONSTRAINT\s+(?<cname>""[^""]+""|\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ValidateConstraintSql();

    [GeneratedRegex(@"\bALTER\s+TABLE\s+(?:ONLY\s+)?(?:(?<schema>""[^""]+""|\w+)\.)?(?<table>""[^""]+""|\w+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AlterTableTarget();

    [GeneratedRegex(@"\bDROP\s+TABLE\s+(?:IF\s+EXISTS\s+)?(?:(?<schema>""[^""]+""|\w+)\.)?(?<table>""[^""]+""|\w+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DropTableTarget();

    [GeneratedRegex(@"(?:\b(?:CREATE|DROP)\s+(?:OR\s+REPLACE\s+)?(?:TRIGGER|POLICY)\b.*?\bON|\bLOCK\s+TABLE)\s+(?:(?<schema>""[^""]+""|\w+)\.)?(?<table>""[^""]+""|\w+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TriggerPolicyOrLockTarget();
}
