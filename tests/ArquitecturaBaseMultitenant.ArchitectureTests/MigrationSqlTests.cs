using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// docs/guides/migracion.md:
/// <list type="bullet">
/// <item>Paso 4: el SQL de una migración va en una línea, sin <c>\r</c>, para que Windows y Linux generen el mismo SQL.</item>
/// <item>Migraciones sin bloqueos (KAN-33), en toda migración posterior a <see cref="NonBlockingCutoff"/> salvo las de
/// <see cref="ExemptAfterCutoff"/>. EF corre cada <c>Up</c> y cada <c>Down</c> en una transacción, pero la confirma antes de
/// cada sentencia con <c>suppressTransaction: true</c> y abre otra para lo que sigue. Por eso, en cada método:
/// <list type="number">
/// <item>lo suprimido va antes de la primera sentencia en transacción, nunca después, una sentencia por llamada, y es
/// repetible por la operación misma si el método tiene algo más;</item>
/// <item>la parte en transacción, si tiene DDL, empieza con <c>SET LOCAL lock_timeout</c>, también sobre tablas nuevas, y
/// nada después lo cambia;</item>
/// <item>un índice sobre una tabla existente va con nombre y con <c>CONCURRENTLY</c>, después de su <c>DROP INDEX
/// CONCURRENTLY IF EXISTS</c> con el esquema de la tabla, y uno que ya existe se reemplaza con otro nombre, nunca
/// borrándolo primero; una clave <c>UNIQUE</c> o <c>PRIMARY KEY</c> se le adjunta con <c>USING INDEX</c>, y ni un
/// <c>EXCLUDE</c> (salvo como excepción anotada) ni una restricción de columna dentro de <c>ADD COLUMN</c> van sobre ella;</item>
/// <item>una FK o un CHECK sobre una tabla existente entra con <c>NOT VALID</c>, en la transacción, y su <c>VALIDATE
/// CONSTRAINT</c>, suprimido, va en una migración posterior;</item>
/// <item>lo que el guardia no puede leer es violación (también un comentario SQL o un texto <c>E'…'</c> dentro del string,
/// y un esquema explícito), y un helper o una extensión del builder que no conoce cuenta como DDL en transacción; un nombre
/// del SQL sin comillas se lee en minúsculas, como lo lee PostgreSQL.</item>
/// </list></item>
/// </list>
/// </summary>
public sealed partial class MigrationSqlTests
{
    private static readonly string MigrationsPath = Path.Combine(SolutionRoot.FullPath, "src",
        "ArquitecturaBaseMultitenant.Infrastructure", "Persistence", "Migrations");

    private static readonly string GuidePath = Path.Combine(SolutionRoot.FullPath, "docs", "guides", "migracion.md");

    // La regla de una línea nació con InvitationWhatsAppConsent (2026-11-09); lo de antes ya corrió en todas las bases.
    private const string RuleSince = "20261109003140";

    // KAN-33: hasta WhatsAppChatIndexes, todo corrió con las reglas de antes; desde la migración siguiente rigen las de
    // migraciones sin bloqueos.
    internal const string NonBlockingCutoff = "20261129182125";

    // Las únicas posteriores al corte que no cumplen, cada una con su motivo, que también dice docs/guides/migracion.md. No
    // se suma ninguna sin anotarla allá.
    private static readonly Dictionary<string, string> ExemptAfterCutoff = new(StringComparer.Ordinal)
    {
        ["20261130012201_FormCatalogItemValueType"] =
            "Tanda 15A, que no salió a ningún ambiente: FormCatalogItems tiene tres días y no hay producción. Corre entera en "
            + "una transacción, con LOCK TABLE ... IN ACCESS EXCLUSIVE MODE de FormCatalogs y FormCatalogItems.",
        ["20261202125231_AddWhatsAppWabaOwnerExclusion"] =
            "Tanda 17 (KAN-54): PostgreSQL no admite una EXCLUDE con USING INDEX ni NOT VALID, así que se construye con "
            + "WhatsAppChannels tomada (ACCESS EXCLUSIVE). La tabla es chica (un número por fila) y la migración lleva "
            + "lock_timeout: si no consigue el bloqueo, falla y se reintenta.",
    };

    // Lista blanca: los helpers de RLS del proyecto, con el esquema y la tabla legibles, después del CreateTable de esa
    // tabla. El guardia sabe qué hacen: DDL en transacción. Sobre una tabla que el método no creó, o cualquier otra extensión
    // o helper que reciba el builder, cuenta igual como DDL en transacción, sin que el guardia pueda leerlo.
    private static readonly HashSet<string> RlsHelpers = new(StringComparer.Ordinal)
    {
        "EnableTenantRls", "EnablePublicRls", "EnablePartiesRls", "PreventUpdateDelete",
    };

    private const string ConcurrentIndexAnnotation = "Npgsql:CreatedConcurrently";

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
        var subject = Directory.EnumerateFiles(MigrationsPath, "*.cs")
            .Where(path => IsSubjectToSafetyRules(Path.GetFileName(path)))
            .Select(path => new MigrationSource(Path.GetFileName(path), File.ReadAllText(path)))
            .ToArray();

        Assert.Empty(FindSafetyViolations(subject));
    }

    /// <summary>
    /// docs/guides/migracion.md, punto 3: un índice que ya existe se reemplaza con otro nombre, y el viejo sale recién después.
    /// El par <c>DROP INDEX CONCURRENTLY IF EXISTS</c> + <c>CREATE INDEX CONCURRENTLY</c> con el nombre de uno que ya estaba lo
    /// borra primero: mientras se construye el nuevo no hay ninguno, y si el <c>CREATE</c> se corta queda solo uno inválido
    /// (KAN-185). Para saber qué índices había, el guardia recorre todas las migraciones, también las anteriores al corte.
    /// </summary>
    [Fact]
    public void Migrations_after_cutoff_replace_an_existing_index_under_another_name()
    {
        var all = Directory.EnumerateFiles(MigrationsPath, "*.cs")
            .Where(path => TimestampedMigration().IsMatch(Path.GetFileName(path)))
            .Select(path => new MigrationSource(Path.GetFileName(path), File.ReadAllText(path)))
            .ToArray();

        Assert.Contains(all, source => source.FileName.StartsWith(NonBlockingCutoff, StringComparison.Ordinal));
        Assert.Empty(FindIndexesReplacedInPlace(all));
    }

    [Theory]
    [InlineData("20261129182125_WhatsAppChatIndexes.cs", false)]
    [InlineData("20261130012201_FormCatalogItemValueType.cs", false)]
    [InlineData("20261130012201_FormCatalogItemValueType.Designer.cs", false)]
    [InlineData("20261202125231_AddWhatsAppWabaOwnerExclusion.cs", false)]
    [InlineData("20261202125354_AddWhatsAppChannelHealthAndBroadcastPause.cs", true)]
    [InlineData("20261129182126_NextMigration.cs", true)]
    [InlineData("20261130160153_AssistantPersonalBudgetAndDeletedExportLabels.cs", true)]
    [InlineData("20261201090000_OutboxRetention.cs", true)]
    public void Safety_cutoff_exempts_through_20261129182125_and_the_listed_exceptions(string fileName, bool expected) =>
        Assert.Equal(expected, IsSubjectToSafetyRules(fileName));

    [Fact]
    public void Safety_exceptions_name_existing_migrations_after_the_cutoff_with_their_reason_in_the_guide()
    {
        var guide = File.ReadAllText(GuidePath);

        Assert.All(ExemptAfterCutoff, exception =>
        {
            Assert.True(File.Exists(Path.Combine(MigrationsPath, exception.Key + ".cs")), exception.Key);
            Assert.True(string.CompareOrdinal(exception.Key, NonBlockingCutoff) > 0, exception.Key);
            Assert.False(string.IsNullOrWhiteSpace(exception.Value), exception.Key);
            Assert.Contains(exception.Key, guide, StringComparison.Ordinal);
        });
        Assert.Contains(NonBlockingCutoff, guide, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("20261128210643_OutboxRotationIndex.cs")]
    [InlineData("20261129182125_WhatsAppChatIndexes.cs")]
    public void Safety_validator_accepts_reference_concurrent_index_migrations(string fileName)
    {
        var source = File.ReadAllText(Path.Combine(MigrationsPath, fileName));

        Assert.Empty(FindSafetyViolations(fileName, source));
    }

    [Fact]
    public void Safety_validator_accepts_a_repeatable_prefix_new_tables_and_constraints_validated_in_a_later_migration()
    {
        const string addNotes = """"
            using Microsoft.EntityFrameworkCore.Migrations;

            public partial class AddNotes : Migration
            {
                private const string Schema = "tenant";

                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_ExistingItems_Name";""", suppressTransaction: true);
                    migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_ExistingItems_Name" ON tenant."ExistingItems" ("Name");""", suppressTransaction: true);
                    migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
                    migrationBuilder.CreateTable(
                        name: "NewItems",
                        schema: Schema,
                        columns: table => new { Id = table.Column<Guid>(nullable: false), TenantId = table.Column<Guid>(nullable: false) },
                        constraints: table => table.ForeignKey(name: "FK_NewItems_Tenants_TenantId", column: x => x.TenantId, principalSchema: "platform", principalTable: "Tenants", principalColumn: "Id"));
                    migrationBuilder.CreateIndex(name: "IX_NewItems_TenantId", schema: Schema, table: "NewItems", column: "TenantId");
                    migrationBuilder.CreateIndex("IX_NewItems_Id", "NewItems", "Id", Schema);
                    migrationBuilder.EnableTenantRls(Schema, "NewItems");
                    migrationBuilder.AddColumn<string>(name: "Notes", schema: Schema, table: "ExistingItems", type: "text", nullable: true);
                    migrationBuilder.Sql($"""ALTER TABLE {Schema}."ExistingItems" ADD CONSTRAINT "CK_ExistingItems_Notes" CHECK ("Notes" <> '') NOT VALID;""");
                    migrationBuilder.Sql("""ALTER TABLE tenant."ExistingItems" ADD CONSTRAINT "FK_ExistingItems_Parent" FOREIGN KEY ("ParentId") REFERENCES tenant."ParentItems" ("Id") ON DELETE RESTRICT NOT VALID;""");
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_ExistingItems_Name";""", suppressTransaction: true);
                    migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
                    migrationBuilder.DropForeignKey(name: "FK_ExistingItems_Parent", schema: Schema, table: "ExistingItems");
                    migrationBuilder.DropCheckConstraint(name: "CK_ExistingItems_Notes", schema: Schema, table: "ExistingItems");
                    migrationBuilder.DropColumn(name: "Notes", schema: Schema, table: "ExistingItems");
                    migrationBuilder.DropTable(name: "NewItems", schema: Schema);
                }
            }
            """";
        const string validateNotes = """"
            using Microsoft.EntityFrameworkCore.Migrations;

            public partial class ValidateNotes : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("""ALTER TABLE tenant."ExistingItems" VALIDATE CONSTRAINT "CK_ExistingItems_Notes";""", suppressTransaction: true);
                    migrationBuilder.Sql("""ALTER TABLE tenant."ExistingItems" VALIDATE CONSTRAINT "FK_ExistingItems_Parent";""", suppressTransaction: true);
                    migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
                    migrationBuilder.AddColumn<string>(name: "Tag", schema: "tenant", table: "ExistingItems", type: "text", nullable: true);
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
                    migrationBuilder.DropColumn(name: "Tag", schema: "tenant", table: "ExistingItems");
                }
            }
            """";

        Assert.Empty(FindSafetyViolations(
        [
            new MigrationSource("20261201000000_AddNotes.cs", addNotes),
            new MigrationSource("20261201000100_ValidateNotes.cs", validateNotes),
        ]));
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

    [Theory]
    [InlineData("20261212145203_FormReadingEvidence.cs", "Down", "FormDocuments", "IX_FormDocuments_ReadingEvidence", true)]
    [InlineData("20261212145203_FormReadingEvidence.cs", "Up", "FormDocuments", "IX_FormDocuments_ReadingEvidence", false)]
    [InlineData("20261212145203_FormReadingEvidence.cs", "Down", "FormDocuments", "IX_AnotherIndex", false)]
    [InlineData("20261212145203_FormReadingEvidence.cs", "Down", "FormRecords", "IX_FormDocuments_ReadingEvidence", false)]
    [InlineData("20261213010000_AnotherMigration.cs", "Down", "FormDocuments", "IX_FormDocuments_ReadingEvidence", false)]
    public void Reading_evidence_atomically_drops_only_its_index_when_reverting(
        string file, string method, string table, string name, bool expected)
    {
        var source = $$"""
            public partial class FormReadingEvidence : Migration
            {
                protected override void {{method}}(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
                    migrationBuilder.DropIndex(name: "{{name}}", table: "{{table}}", schema: "tenant");
                }
            }
            """;
        Assert.Equal(expected, FindSafetyViolations(file, source).Count == 0);
    }

    [Theory]
    [InlineData("""migrationBuilder.AddUniqueConstraint("AK_Orders_Code", "Orders", "Code", schema: "tenant");""", "AddUniqueConstraint")]
    [InlineData("""migrationBuilder.AddPrimaryKey("PK_Orders", "Orders", "Id", schema: "tenant");""", "AddPrimaryKey")]
    public void Safety_validator_rejects_keys_that_build_their_index_with_the_table_taken(string operation, string expectedOperation)
    {
        var source = MigrationWithUp($$"""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); {{operation}}""");

        var violations = FindSafetyViolations("20261201000000_BadKey.cs", source);

        Assert.Contains(violations, message => message.Contains(expectedOperation, StringComparison.Ordinal)
            && message.Contains("USING INDEX", StringComparison.Ordinal));
    }

    /// <summary>
    /// Escritas en SQL, una clave <c>UNIQUE</c> o <c>PRIMARY KEY</c> construyen su índice con la tabla tomada igual que
    /// <c>AddUniqueConstraint</c> (<c>USING INDEX TABLESPACE</c> no las adjunta a nada), <c>EXCLUDE</c> no se puede adjuntar
    /// a un índice, y una restricción de columna dentro de <c>ADD COLUMN</c> recorre la tabla con el bloqueo tomado.
    /// </summary>
    [Theory]
    [InlineData("""ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"AK_Orders_Code\" UNIQUE (\"Code\");""", "UNIQUE 'AK_Orders_Code'")]
    [InlineData("""ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"AK_Orders\"\"Code\" UNIQUE (\"Code\");""", "UNIQUE 'AK_Orders\"Code'")]
    [InlineData("""ALTER TABLE tenant.\"Orders\" ADD UNIQUE NULLS NOT DISTINCT (\"Code\") USING INDEX TABLESPACE fast;""", "UNIQUE '<sin nombre>'")]
    [InlineData("""ALTER TABLE tenant.\"Orders\" ADD COLUMN \"Tag\" text, ADD CONSTRAINT pk_orders PRIMARY   KEY (\"Id\");""", "PRIMARY KEY 'pk_orders'")]
    [InlineData("""ALTER TABLE IF EXISTS tenant.\"Orders\" ADD CONSTRAINT \"EX_Orders_Period\" EXCLUDE USING gist (\"Room\" WITH =, \"Period\" WITH &&);""", "EXCLUDE 'EX_Orders_Period'")]
    [InlineData("""ALTER TABLE tenant.\"Orders\" ADD COLUMN \"Code\" text UNIQUE;""", "restricción de columna")]
    [InlineData("""ALTER TABLE tenant.\"Orders\" ADD \"UserId\" uuid REFERENCES identity.\"AspNetUsers\" (\"Id\");""", "restricción de columna")]
    public void Safety_validator_rejects_keys_exclusions_and_column_constraints_written_in_sql_on_existing_tables(string ddl, string expectedFragment)
    {
        var source = MigrationWithUp($$"""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("{{ddl}}");""");

        var violations = FindSafetyViolations("20261201000000_SqlKey.cs", source);

        Assert.Contains(violations, message => message.Contains(expectedFragment, StringComparison.Ordinal));
    }

    /// <summary>
    /// La clave que se adjunta con <c>USING INDEX</c>, una clave sobre la tabla que el método crea y una columna sin
    /// restricción (un texto entre comillas no es una cláusula) no construyen nada con una tabla existente tomada. Suprimida,
    /// la clave adjunta igual va en la parte en transacción.
    /// </summary>
    [Theory]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"AK_Orders_Code\" UNIQUE USING INDEX \"IX_Orders_Code\" DEFERRABLE INITIALLY DEFERRED;");""")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"AK_Orders\"\"Code\" UNIQUE USING INDEX \"IX_Orders_Code\" DEFERRABLE INITIALLY DEFERRED;");""")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD PRIMARY KEY USING INDEX \"IX_Orders_Id\";");""")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.CreateTable(name: "Lines", schema: "tenant", columns: table => new { Id = table.Column<Guid>() }); migrationBuilder.Sql("ALTER TABLE tenant.\"Lines\" ADD CONSTRAINT \"AK_Lines_Id\" UNIQUE (\"Id\"), ADD COLUMN \"Code\" text UNIQUE;");""")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD COLUMN \"Kind\" text DEFAULT 'unique check', ADD COLUMN IF NOT EXISTS \"Note\" varchar(20);");""")]
    public void Safety_validator_accepts_keys_attached_to_an_existing_index_and_plain_columns(string upBody) =>
        Assert.Empty(FindSafetyViolations("20261201000000_SqlKeyOk.cs", MigrationWithUp(upBody)));

    [Fact]
    public void Safety_validator_wants_a_key_attached_with_using_index_inside_the_transaction()
    {
        var source = MigrationWithUp("""migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"AK_Orders_Code\" UNIQUE USING INDEX \"IX_Orders_Code\";", suppressTransaction: true);""");

        var violations = FindSafetyViolations("20261201000000_KeySuppressed.cs", source);

        Assert.Contains(violations, message => message.Contains("'AK_Orders_Code'", StringComparison.Ordinal)
            && message.Contains("suppressTransaction", StringComparison.Ordinal));
    }

    /// <summary>
    /// PostgreSQL pasa a minúsculas un nombre sin comillas: <c>tenant.IX_Orders_Tag</c> es <c>ix_orders_tag</c>, y su
    /// <c>DROP</c> no suelta el <c>"IX_Orders_Tag"</c> inválido que dejó un corte. El guardia los lee igual que la base.
    /// </summary>
    [Theory]
    [InlineData("""tenant.IX_Orders_Tag;""", """\"IX_Orders_Tag\" ON tenant.\"Orders\" (\"Tag\");""", false)]
    [InlineData("""Tenant.\"IX_Orders_Tag\";""", """\"IX_Orders_Tag\" ON tenant.\"Orders\" (\"Tag\");""", true)]
    [InlineData("""TENANT.IX_ORDERS_TAG;""", """ix_orders_tag ON tenant.orders (\"Tag\");""", true)]
    public void Safety_validator_folds_unquoted_sql_names_like_postgresql(string dropped, string created, bool expectedValid)
    {
        var source = MigrationWithUp($$"""migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS {{dropped}}", suppressTransaction: true); migrationBuilder.Sql("CREATE INDEX CONCURRENTLY {{created}}", suppressTransaction: true);""");

        var violations = FindSafetyViolations("20261201000000_Folded.cs", source);

        Assert.Equal(expectedValid, !violations.Any(message => message.Contains("DROP INDEX CONCURRENTLY IF EXISTS previo", StringComparison.Ordinal)));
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

    /// <summary>
    /// El <c>DROP INDEX CONCURRENTLY IF EXISTS</c> previo suelta el índice inválido que dejó un corte. Sin el esquema de la
    /// tabla busca por el <c>search_path</c> y no lo encuentra, y un índice sin nombre no tiene <c>DROP</c> que lo suelte.
    /// </summary>
    [Theory]
    [InlineData("""migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"IX_Orders_Tag\";", suppressTransaction: true); migrationBuilder.Sql("CREATE INDEX CONCURRENTLY \"IX_Orders_Tag\" ON tenant.\"Orders\" (\"Tag\");", suppressTransaction: true);""", "'tenant.IX_Orders_Tag'")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("CREATE INDEX ON tenant.\"Orders\" (\"Tag\");");""", "sin nombre")]
    [InlineData("""migrationBuilder.Sql("CREATE INDEX CONCURRENTLY ON tenant.\"Orders\" (\"Tag\");", suppressTransaction: true);""", "sin nombre")]
    public void Safety_validator_wants_each_concurrent_index_named_and_dropped_first_in_its_schema(string upBody, string expectedFragment)
    {
        var violations = FindSafetyViolations("20261201000000_UnsafeIndex.cs", MigrationWithUp(upBody));

        Assert.Contains(violations, message => message.Contains(expectedFragment, StringComparison.Ordinal));
    }

    /// <summary>
    /// PostgreSQL pasa a minúsculas lo que va sin comillas: <c>TENANT."IX_Orders_Tag"</c> es el índice de
    /// <c>tenant."Orders"</c>, y <c>ALTER TABLE TENANT."Orders"</c> toca la tabla que EF acaba de crear en <c>tenant</c>.
    /// </summary>
    [Theory]
    [InlineData("""migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS TENANT.\"IX_Orders_Tag\";", suppressTransaction: true); migrationBuilder.Sql("CREATE INDEX CONCURRENTLY \"IX_Orders_Tag\" ON tenant.\"Orders\" (\"Tag\");", suppressTransaction: true);""")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.CreateTable(name: "Orders", schema: "tenant", columns: table => new { Id = table.Column<Guid>() }); migrationBuilder.Sql("ALTER TABLE TENANT.\"Orders\" ADD CONSTRAINT \"CK_Orders_Total\" CHECK (\"Total\" >= 0);");""")]
    public void Safety_validator_folds_unquoted_sql_identifiers_to_lower_case_like_postgresql(string upBody) =>
        Assert.Empty(FindSafetyViolations("20261201000000_FoldedNames.cs", MigrationWithUp(upBody)));

    /// <summary>Entre comillas, el caso cuenta: el <c>DROP</c> de <c>"TENANT"</c> no suelta el índice de <c>tenant</c>.</summary>
    [Fact]
    public void Safety_validator_keeps_the_case_of_quoted_sql_identifiers()
    {
        var violations = FindSafetyViolations("20261201000000_QuotedSchema.cs", MigrationWithUp("""
            migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"TENANT\".\"IX_Orders_Tag\";", suppressTransaction: true);
            migrationBuilder.Sql("CREATE INDEX CONCURRENTLY \"IX_Orders_Tag\" ON tenant.\"Orders\" (\"Tag\");", suppressTransaction: true);
            """));

        Assert.Contains(violations, message => message.Contains("previo de 'tenant.IX_Orders_Tag'", StringComparison.Ordinal));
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

    /// <summary>
    /// Un <c>ALTER TABLE</c> lleva varias acciones separadas por comas, y puede llevar <c>IF EXISTS</c> antes de la tabla:
    /// cada <c>ADD CONSTRAINT</c> se revisa igual.
    /// </summary>
    [Theory]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD COLUMN \"Tag\" text, ADD CONSTRAINT \"CK_Orders_Total\" CHECK (\"Total\" >= 0);");""")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE IF EXISTS tenant.\"Orders\" ADD CONSTRAINT \"CK_Orders_Total\" CHECK (\"Total\" >= 0);");""")]
    public void Safety_validator_reads_every_action_of_an_alter_table(string upBody)
    {
        var violations = FindSafetyViolations("20261201000000_CompoundAlter.cs", MigrationWithUp(upBody));

        Assert.Contains(violations, message => message.Contains("CK_Orders_Total", StringComparison.Ordinal)
            && message.Contains("NOT VALID", StringComparison.Ordinal));
    }

    /// <summary>
    /// Un <c>UNIQUE</c>, un <c>PRIMARY KEY</c> o un <c>EXCLUDE</c> escritos en SQL sobre una tabla existente construyen su índice
    /// con la tabla tomada, como <c>AddUniqueConstraint</c>: los dos primeros solo adjuntando un índice ya construido con
    /// <c>USING INDEX</c>; el tercero, que no lo admite, solo como excepción anotada.
    /// </summary>
    [Theory]
    [InlineData("""UNIQUE (\"Code\")""", "UNIQUE")]
    [InlineData("""PRIMARY KEY (\"Id\")""", "PRIMARY KEY")]
    [InlineData("""EXCLUDE USING gist (\"Code\" WITH =)""", "EXCLUDE")]
    public void Safety_validator_rejects_unique_and_exclusion_constraints_written_in_sql(string constraint, string kind)
    {
        var add = MigrationWithUp($$"""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"UX_Orders_Code\" {{constraint}};");""");
        var attach = MigrationWithUp("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"UX_Orders_Code\" UNIQUE USING INDEX \"IX_Orders_Code\";");""");

        Assert.Contains(FindSafetyViolations("20261201000000_Add.cs", add),
            message => message.Contains(kind + " 'UX_Orders_Code'", StringComparison.Ordinal));
        Assert.Empty(FindSafetyViolations("20261201000000_Attach.cs", attach));
    }

    /// <summary>
    /// <c>NOT VALID</c> cuenta solo como cláusula de la acción. Dentro de un texto entre comillas o de la expresión del
    /// <c>CHECK</c> no lo es, y la restricción recorrería la tabla con el bloqueo tomado aunque se valide después.
    /// </summary>
    [Theory]
    [InlineData("""CHECK (\"Status\" <> 'NOT VALID')""")]
    [InlineData("""CHECK (NOT valid)""")]
    public void Safety_validator_reads_not_valid_only_as_a_clause_of_the_action(string check)
    {
        var add = MigrationWithUp($$"""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"CK_Orders_Status\" {{check}};");""");
        var addNotValid = MigrationWithUp($$"""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"CK_Orders_Status\" {{check}} NOT VALID;");""");
        var validate = MigrationWithUp("""migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" VALIDATE CONSTRAINT \"CK_Orders_Status\";", suppressTransaction: true);""");

        Assert.Contains(
            FindSafetyViolations([new MigrationSource("20261201000000_Add.cs", add), new MigrationSource("20261201000100_Validate.cs", validate)]),
            message => message.Contains("'CK_Orders_Status'", StringComparison.Ordinal) && message.Contains("debe agregarse con NOT VALID", StringComparison.Ordinal));
        Assert.Empty(FindSafetyViolations([new MigrationSource("20261201000000_Add.cs", addNotValid), new MigrationSource("20261201000100_Validate.cs", validate)]));
    }

    /// <summary>
    /// Un esquema explícito, con nombre o en su posición, que el guardia no lee no es el de siempre: si lo fuera, el
    /// <c>CreateTable</c> de una tabla nueva eximiría el índice sobre la existente del mismo nombre en otro esquema.
    /// </summary>
    [Theory]
    [InlineData("""migrationBuilder.CreateTable(name: "Orders", schema: NewSchema, columns: table => new { Id = table.Column<Guid>() }); migrationBuilder.CreateIndex(name: "IX_Orders_Tag", schema: ExistingSchema, table: "Orders", column: "Tag");""", "no puede leer el esquema")]
    [InlineData("""migrationBuilder.CreateTable(name: "Orders", columns: table => new { Id = table.Column<Guid>() }); migrationBuilder.CreateIndex("IX_Orders_Tag", "Orders", "Tag", "tenant");""", "CreateIndex 'IX_Orders_Tag'")]
    public void Safety_validator_never_takes_an_explicit_schema_for_the_default_one(string ddl, string expectedFragment)
    {
        var source = MigrationWithUp(
            $$"""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); {{ddl}}""",
            """private static readonly string NewSchema = "scratch"; private static readonly string ExistingSchema = "tenant";""");

        var violations = FindSafetyViolations("20261201000000_ExplicitSchema.cs", source);

        Assert.Contains(violations, message => message.Contains(expectedFragment, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""migrationBuilder.AddColumn<string>("Tag", "Orders", schema: "tenant");""", "lock_timeout")]
    [InlineData("""migrationBuilder.AddColumn<string>("Tag", "Orders", schema: "tenant"); migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");""", "antes")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '0';"); migrationBuilder.AddColumn<string>("Tag", "Orders", schema: "tenant");""", "inválido")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';", suppressTransaction: true); migrationBuilder.AddColumn<string>("Tag", "Orders", schema: "tenant");""", "suppressTransaction")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("SET lock_timeout = 0;"); migrationBuilder.AddColumn<string>("Tag", "Orders", schema: "tenant");""", "le saca el tope")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s'; RESET lock_timeout;"); migrationBuilder.AddColumn<string>("Tag", "Orders", schema: "tenant");""", "le saca el tope")]
    public void Safety_validator_enforces_valid_lock_timeout_before_transactional_ddl(string upBody, string expectedFragment)
    {
        var violations = FindSafetyViolations("20261201000000_BadLockTimeout.cs", MigrationWithUp(upBody));

        Assert.Contains(violations, message => message.Contains(expectedFragment, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Punto 1: EF confirma la transacción antes de cada sentencia suprimida. Lo suprimido después de algo en transacción
    /// deja la migración a medias si se corta (al reintentar, <c>42701 column already exists</c>) y pierde el
    /// <c>SET LOCAL lock_timeout</c> para lo que sigue.
    /// </summary>
    [Theory]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.AddColumn<string>("Scope", "Orders", schema: "tenant"); migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS tenant.\"IX_Orders_Scope\";", suppressTransaction: true); migrationBuilder.Sql("CREATE INDEX CONCURRENTLY \"IX_Orders_Scope\" ON tenant.\"Orders\" (\"Scope\");", suppressTransaction: true);""", "después")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" VALIDATE CONSTRAINT \"CK_Orders_Old\";", suppressTransaction: true); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"CK_Orders_New\" CHECK (\"Total\" > 0) NOT VALID;");""", "después")]
    [InlineData("""migrationBuilder.Sql("UPDATE tenant.\"Orders\" SET \"Scope\" = 'Business' WHERE \"Scope\" IS NULL;"); migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS tenant.\"IX_Orders_Scope\";", suppressTransaction: true);""", "después")]
    [InlineData("""migrationBuilder.Sql("ALTER TYPE tenant.\"order_state\" ADD VALUE 'Closed';", suppressTransaction: true); migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.AddColumn<string>("Scope", "Orders", schema: "tenant");""", "repetible")]
    [InlineData("""migrationBuilder.Sql("SET lock_timeout = '5s'; ALTER TABLE tenant.\"Orders\" VALIDATE CONSTRAINT \"CK_Orders_Old\";", suppressTransaction: true);""", "única sentencia")]
    [InlineData("""migrationBuilder.Sql("ALTER TABLE IF EXISTS tenant.\"Orders\" ADD COLUMN \"Tag\" text;", suppressTransaction: true); migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.AddColumn<string>("Scope", "Orders", schema: "tenant");""", "repetible")]
    [InlineData("""migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD COLUMN IF NOT EXISTS \"Tag\" text, ADD COLUMN \"Note\" text;", suppressTransaction: true); migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.AddColumn<string>("Scope", "Orders", schema: "tenant");""", "repetible")]
    [InlineData("""migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS tenant.\"IX_Orders_Tag\";", suppressTransaction: true); migrationBuilder.Sql("CREATE UNIQUE INDEX CONCURRENTLY \"IX_Orders_Tag\" ON tenant.\"Orders\" (\"Tag\");", suppressTransaction: true); migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.AddColumn<string>("Scope", "Orders", schema: "tenant");""", "índice único")]
    public void Safety_validator_keeps_suppressed_statements_before_the_transaction_and_repeatable(string upBody, string expectedFragment)
    {
        var violations = FindSafetyViolations("20261201000000_MixedTransaction.cs", MigrationWithUp(upBody));

        Assert.Contains(violations, message => message.Contains(expectedFragment, StringComparison.Ordinal));
    }

    /// <summary>
    /// Lo repetible se lee en la operación misma: el <c>IF NOT EXISTS</c> de <c>ADD VALUE</c> o de cada acción de un
    /// <c>ALTER TABLE</c>, un <c>VALIDATE CONSTRAINT</c>, un <c>SET</c> o un <c>RESET</c>.
    /// </summary>
    [Theory]
    [InlineData("""migrationBuilder.Sql("ALTER TYPE tenant.\"order_state\" ADD VALUE IF NOT EXISTS 'Closed';", suppressTransaction: true);""")]
    [InlineData("""migrationBuilder.Sql("ALTER TABLE IF EXISTS tenant.\"Orders\" ADD COLUMN IF NOT EXISTS \"Tag\" numeric(18, 6), DROP COLUMN IF EXISTS \"Old\";", suppressTransaction: true);""")]
    [InlineData("""migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" VALIDATE CONSTRAINT \"CK_Orders_Total\";", suppressTransaction: true); migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);""")]
    public void Safety_validator_accepts_repeatable_operations_before_the_transaction(string prefix)
    {
        var source = MigrationWithUp($$"""{{prefix}} migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.AddColumn<string>("Scope", "Orders", schema: "tenant");""");

        Assert.Empty(FindSafetyViolations("20261201000000_RepeatablePrefix.cs", source));
    }

    /// <summary>
    /// El índice único va solo, en su propia migración (migracion.md, punto 3): así ningún reintento de una parte en
    /// transacción lo borra cuando ya es válido.
    /// </summary>
    [Fact]
    public void Safety_validator_accepts_a_unique_index_alone_in_its_migration()
    {
        var source = MigrationWithUp("""migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS tenant.\"IX_Orders_Tag\";", suppressTransaction: true); migrationBuilder.Sql("CREATE UNIQUE INDEX CONCURRENTLY \"IX_Orders_Tag\" ON tenant.\"Orders\" (\"Tag\");", suppressTransaction: true);""");

        Assert.Empty(FindSafetyViolations("20261201000000_UniqueIndexAlone.cs", source));
    }

    /// <summary>
    /// Punto 2: en la misma transacción que su <c>ADD ... NOT VALID</c>, el <c>VALIDATE</c> recorre la tabla con el bloqueo
    /// fuerte del <c>ADD</c> tomado; suprimido después, mezcla.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Safety_validator_rejects_validate_in_the_migration_that_adds_the_constraint(bool suppressValidate)
    {
        var suppress = suppressValidate ? ", suppressTransaction: true" : string.Empty;
        var source = MigrationWithUp($$"""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"CK_Orders_Total\" CHECK (\"Total\" >= 0) NOT VALID;"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" VALIDATE CONSTRAINT \"CK_Orders_Total\";"{{suppress}});""");

        var violations = FindSafetyViolations("20261201000000_SameMigration.cs", source);

        Assert.Contains(violations, message => message.Contains("VALIDATE CONSTRAINT 'CK_Orders_Total'", StringComparison.Ordinal)
            && message.Contains("a la de su ADD CONSTRAINT", StringComparison.Ordinal));
    }

    [Fact]
    public void Safety_validator_wants_each_validate_suppressed_and_in_a_migration_after_its_not_valid()
    {
        var validateFirst = MigrationWithUp("""migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" VALIDATE CONSTRAINT \"CK_Orders_Total\";", suppressTransaction: true);""");
        var addBoth = MigrationWithUp("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"CK_Orders_Total\" CHECK (\"Total\" >= 0) NOT VALID;"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"FK_Orders_Users\" FOREIGN KEY (\"UserId\") REFERENCES identity.\"AspNetUsers\" (\"Id\") NOT VALID;");""");
        var validateInTransaction = MigrationWithUp("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" VALIDATE CONSTRAINT \"FK_Orders_Users\";");""");

        var violations = FindSafetyViolations(
        [
            new MigrationSource("20261201000000_ValidateFirst.cs", validateFirst),
            new MigrationSource("20261201000100_AddBoth.cs", addBoth),
            new MigrationSource("20261201000200_ValidateInTransaction.cs", validateInTransaction),
        ]);

        Assert.Contains(violations, message => message.StartsWith("20261201000100_AddBoth.cs", StringComparison.Ordinal)
            && message.Contains("CK_Orders_Total", StringComparison.Ordinal) && message.Contains("migración posterior", StringComparison.Ordinal));
        Assert.DoesNotContain(violations, message => message.Contains("FK_Orders_Users", StringComparison.Ordinal)
            && message.Contains("migración posterior", StringComparison.Ordinal));
        Assert.Contains(violations, message => message.StartsWith("20261201000200_ValidateInTransaction.cs", StringComparison.Ordinal)
            && message.Contains("FK_Orders_Users", StringComparison.Ordinal) && message.Contains("suppressTransaction: true", StringComparison.Ordinal));
    }

    /// <summary>
    /// El <c>ADD CONSTRAINT ... NOT VALID</c> va en la transacción: suprimido, espera su bloqueo sin <c>lock_timeout</c>, y si
    /// el bundle se corta antes de anotar la migración, el reintento falla porque la restricción ya existe.
    /// </summary>
    [Fact]
    public void Safety_validator_wants_add_constraint_not_valid_inside_the_transaction()
    {
        var addSuppressed = MigrationWithUp("""migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" ADD CONSTRAINT \"CK_Orders_Total\" CHECK (\"Total\" >= 0) NOT VALID;", suppressTransaction: true);""");
        var validate = MigrationWithUp("""migrationBuilder.Sql("ALTER TABLE tenant.\"Orders\" VALIDATE CONSTRAINT \"CK_Orders_Total\";", suppressTransaction: true);""");

        var violations = FindSafetyViolations(
        [
            new MigrationSource("20261201000000_AddSuppressed.cs", addSuppressed),
            new MigrationSource("20261201000100_ValidateLater.cs", validate),
        ]);

        Assert.Contains(violations, message => message.StartsWith("20261201000000_AddSuppressed.cs", StringComparison.Ordinal)
            && message.Contains("CK_Orders_Total", StringComparison.Ordinal) && message.Contains("suppressTransaction", StringComparison.Ordinal));
    }

    /// <summary>
    /// Punto 3: <c>CREATE TABLE ... REFERENCES platform."Tenants"</c> toma <c>SHARE ROW EXCLUSIVE</c> sobre la tabla existente y
    /// espera sin límite.
    /// </summary>
    [Fact]
    public void Safety_validator_wants_lock_timeout_for_a_new_table_that_references_an_existing_one()
    {
        var source = MigrationWithUp("""migrationBuilder.CreateTable(name: "Orders", schema: "tenant", columns: table => new { TenantId = table.Column<Guid>(nullable: false) }, constraints: table => table.ForeignKey(name: "FK_Orders_Tenants_TenantId", column: x => x.TenantId, principalSchema: "platform", principalTable: "Tenants", principalColumn: "Id")); migrationBuilder.EnableTenantRls("tenant", "Orders");""");

        var violations = FindSafetyViolations("20261201000000_NewTableWithForeignKey.cs", source);

        Assert.Contains(violations, message => message.Contains("'CreateTable'", StringComparison.Ordinal)
            && message.Contains("lock_timeout", StringComparison.Ordinal));
    }

    /// <summary>Punto 4: lo que el guardia no puede leer es violación, y lo que no conoce cuenta como DDL en transacción.</summary>
    [Theory]
    [InlineData("""migrationBuilder.Sql(OrdersSql.Build());""", "no puede leer")]
    [InlineData("""var sql = "ALTER TABLE tenant.\"Orders\" ADD COLUMN \"Tag\" text;"; migrationBuilder.Sql(sql);""", "no puede leer")]
    [InlineData("""migrationBuilder.Sql($"ALTER TABLE {OrdersSql.Table} ADD COLUMN \"Tag\" text;");""", "no puede leer")]
    [InlineData("""migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS tenant.\"IX_Orders_Tag\";", suppressTransaction: OrdersSql.Concurrent);""", "no puede leer")]
    [InlineData("""if (OrdersSql.Enabled) { migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); }""", "no puede leer")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.EnableTenantRls(OrdersSql.Schema, "Orders");""", "no puede leer")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.CreateTable("Lines", table => new { Id = table.Column<Guid>() }, schema: "tenant"); migrationBuilder.CreateIndex("IX_Lines_Id", "Lines", "Id", schema: "tenant").Annotation("Npgsql:CreatedConcurrently", true);""", "CreatedConcurrently")]
    [InlineData("""migrationBuilder.AddAuditTrigger("tenant", "Orders");""", "lock_timeout")]
    [InlineData("""OrdersSql.Apply(migrationBuilder);""", "lock_timeout")]
    [InlineData("""migrationBuilder.EnableTenantRls("tenant", "Orders");""", "lock_timeout")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';"); migrationBuilder.AddAuditTrigger("tenant", "Orders"); migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS tenant.\"IX_Orders_Tag\";", suppressTransaction: true);""", "después")]
    [InlineData("""migrationBuilder.Sql("SELECT '--'; CREATE INDEX \"IX_Orders_Tag\" ON tenant.\"Orders\" (\"Tag\");");""", "comentario")]
    [InlineData("""migrationBuilder.Sql("SET LOCAL lock_timeout = '5s'; SELECT '/*'; ALTER TABLE tenant.\"Orders\" ADD COLUMN \"Tag\" text; SELECT '*/';");""", "comentario")]
    public void Safety_validator_rejects_what_it_cannot_read_and_counts_unknown_calls_as_ddl(string upBody, string expectedFragment)
    {
        var violations = FindSafetyViolations("20261201000000_Unreadable.cs", MigrationWithUp(upBody));

        Assert.Contains(violations, message => message.Contains(expectedFragment, StringComparison.Ordinal));
    }

    /// <summary>
    /// En un texto <c>E'…'</c> la barra invertida escapa la comilla, y el guardia corta cada texto en su comilla:
    /// <c>E'it\'s'</c> le escondería el <c>ALTER TABLE</c> que sigue. Es ilegible, como un comentario SQL. Con comillas
    /// comunes la comilla se duplica (<c>'it''s'</c>), el guardia lee lo que sigue y <c>'E'</c> es un texto más.
    /// </summary>
    [Theory]
    [InlineData("""migrationBuilder.Sql("SELECT 'it''s', 'E'; ALTER TABLE tenant.\"Orders\" ADD COLUMN \"Tag\" text;");""", "sin SET LOCAL lock_timeout")]
    [InlineData("""migrationBuilder.Sql("SELECT E'it\\'s'; ALTER TABLE tenant.\"Orders\" ADD COLUMN \"Tag\" text;");""", "texto E'")]
    [InlineData("""migrationBuilder.Sql("SELECT e'it\\'s'; ALTER TABLE tenant.\"Orders\" ADD COLUMN \"Tag\" text;");""", "texto E'")]
    public void Safety_validator_reads_past_doubled_quotes_and_rejects_escape_strings(string upBody, string expectedFragment)
    {
        var violations = FindSafetyViolations("20261201000000_Quotes.cs", MigrationWithUp(upBody));

        Assert.Contains(violations, message => message.Contains(expectedFragment, StringComparison.Ordinal));
        Assert.Equal(expectedFragment == "texto E'", violations.Any(message => message.Contains("texto E'", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Una variable, o una constante local que el guardia no puede leer, que se llama como una constante de la clase la
    /// tapa: el guardia no lee ninguna de las dos.
    /// </summary>
    [Theory]
    [InlineData("""var Command = "CREATE INDEX \"IX_Orders_Tag\" ON tenant.\"Orders\" (\"Tag\");";""")]
    [InlineData("""const string Command = SqlCommands.BlockingIndex;""")]
    public void Safety_validator_does_not_read_a_local_that_shadows_a_class_constant(string local)
    {
        var shadowed = MigrationWithUp($$"""{{local}} migrationBuilder.Sql(Command);""", """private const string Command = "SELECT 1;";""");

        var violations = FindSafetyViolations("20261201000000_Shadowed.cs", shadowed);

        Assert.Contains(violations, message => message.Contains("no puede leer", StringComparison.Ordinal));
    }

    [Fact]
    public void Index_guard_rejects_dropping_an_existing_index_to_build_it_again_with_the_same_name()
    {
        var violations = FindIndexesReplacedInPlace(
        [
            new MigrationSource("20261201000000_AddTag.cs", AddTag),
            new MigrationSource("20261201000100_NarrowTag.cs", MigrationWithUp("""
                migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS tenant.\"IX_Orders_Tag\";", suppressTransaction: true);
                migrationBuilder.Sql("CREATE INDEX CONCURRENTLY \"IX_Orders_Tag\" ON tenant.\"Orders\" (\"Tag\") WHERE \"Tag\" IS NOT NULL;", suppressTransaction: true);
                """)),
        ]);

        Assert.Contains(violations, message => message.Contains("20261201000100_NarrowTag.cs (Up)", StringComparison.Ordinal)
            && message.Contains("IX_Orders_Tag", StringComparison.Ordinal) && message.Contains("otro nombre", StringComparison.Ordinal));
    }

    /// <summary>
    /// El nuevo con otro nombre y el viejo después, como <c>DropOutboxDueAndNarrowOrderingIndex</c>; el <c>Down</c> parte de lo
    /// que deja su <c>Up</c>, donde el viejo ya no está, y lo vuelve a crear con su par.
    /// </summary>
    [Fact]
    public void Index_guard_accepts_a_replacement_under_another_name_and_its_symmetric_down()
    {
        const string narrowTag = """"
            using Microsoft.EntityFrameworkCore.Migrations;

            public partial class NarrowTag : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Orders_TagSet";""", suppressTransaction: true);
                    migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_Orders_TagSet" ON tenant."Orders" ("Tag") WHERE "Tag" IS NOT NULL;""", suppressTransaction: true);
                    migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Orders_Tag";""", suppressTransaction: true);
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Orders_Tag";""", suppressTransaction: true);
                    migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_Orders_Tag" ON tenant."Orders" ("Tag");""", suppressTransaction: true);
                    migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Orders_TagSet";""", suppressTransaction: true);
                }
            }
            """";

        Assert.Empty(FindIndexesReplacedInPlace(
        [
            new MigrationSource("20261201000000_AddTag.cs", AddTag),
            new MigrationSource("20261201000100_NarrowTag.cs", narrowTag),
        ]));
    }

    /// <summary>
    /// PostgreSQL acota el nombre de un índice a su esquema: el par de <c>identity</c> no toca el <c>IX_Orders_Tag</c> de
    /// <c>tenant</c>, así que crea uno nuevo y no reemplaza nada.
    /// </summary>
    [Fact]
    public void Index_guard_tracks_the_same_index_name_in_another_schema_as_another_index()
    {
        Assert.Empty(FindIndexesReplacedInPlace(
        [
            new MigrationSource("20261201000000_AddTag.cs", AddTag),
            new MigrationSource("20261201000100_AddIdentityTag.cs", MigrationWithUp("""
                migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS identity.\"IX_Orders_Tag\";", suppressTransaction: true);
                migrationBuilder.Sql("CREATE INDEX CONCURRENTLY \"IX_Orders_Tag\" ON identity.\"Orders\" (\"Tag\");", suppressTransaction: true);
                """)),
        ]));
    }

    /// <summary>Soltar la tabla de otro esquema con el mismo nombre no borra los índices de la de <c>tenant</c>.</summary>
    [Fact]
    public void Index_guard_keeps_the_indexes_of_a_same_named_table_in_another_schema_when_one_is_dropped()
    {
        var violations = FindIndexesReplacedInPlace(
        [
            new MigrationSource("20261201000000_AddTag.cs", AddTag),
            new MigrationSource("20261201000100_NarrowTag.cs", MigrationWithUp("""
                migrationBuilder.DropTable(name: "Orders", schema: "identity");
                migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS tenant.\"IX_Orders_Tag\";", suppressTransaction: true);
                migrationBuilder.Sql("CREATE INDEX CONCURRENTLY \"IX_Orders_Tag\" ON tenant.\"Orders\" (\"Tag\") WHERE \"Tag\" IS NOT NULL;", suppressTransaction: true);
                """)),
        ]);

        Assert.Contains(violations, message => message.Contains("20261201000100_NarrowTag.cs (Up)", StringComparison.Ordinal)
            && message.Contains("IX_Orders_Tag", StringComparison.Ordinal));
    }

    /// <summary>
    /// En el SQL, PostgreSQL pasa a minúsculas lo que va sin comillas y respeta el caso de lo que va entre comillas, donde
    /// <c>""</c> es una comilla; EF pone entre comillas los nombres de sus operaciones. <c>TENANT."IX_Orders_Tag"</c> es el
    /// <c>IX_Orders_Tag</c> que EF creó en <c>tenant</c>, y <c>IX_Orders_Tag</c> sin comillas es <c>ix_orders_tag</c>.
    /// </summary>
    [Theory]
    [InlineData(
        """migrationBuilder.CreateIndex(name: "IX_Orders_Tag", schema: "tenant", table: "Orders", column: "Tag");""",
        """migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS TENANT.\"IX_Orders_Tag\";", suppressTransaction: true); migrationBuilder.Sql("CREATE INDEX CONCURRENTLY \"IX_Orders_Tag\" ON TENANT.\"Orders\" (\"Tag\") WHERE \"Tag\" IS NOT NULL;", suppressTransaction: true);""",
        "tenant.IX_Orders_Tag")]
    [InlineData(
        """migrationBuilder.CreateIndex(name: "IX_Orders\"Tag", schema: "tenant", table: "Orders", column: "Tag");""",
        """migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"tenant\".\"IX_Orders\"\"Tag\";", suppressTransaction: true); migrationBuilder.Sql("CREATE INDEX CONCURRENTLY \"IX_Orders\"\"Tag\" ON Tenant.\"Orders\" (\"Tag\");", suppressTransaction: true);""",
        "tenant.IX_Orders\"Tag")]
    [InlineData(
        """migrationBuilder.Sql("CREATE INDEX IX_Orders_Tag ON tenant.\"Orders\" (\"Tag\");");""",
        """migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS tenant.\"ix_orders_tag\";", suppressTransaction: true); migrationBuilder.Sql("CREATE INDEX CONCURRENTLY Ix_Orders_Tag ON tenant.\"Orders\" (\"Tag\");", suppressTransaction: true);""",
        "tenant.ix_orders_tag")]
    public void Index_guard_folds_unquoted_sql_identifiers_to_lower_case_like_postgresql(string existingUp, string replacingUp, string index)
    {
        var violations = FindIndexesReplacedInPlace(
        [
            new MigrationSource("20261201000000_AddTag.cs", MigrationWithUp(existingUp)),
            new MigrationSource("20261201000100_NarrowTag.cs", MigrationWithUp(replacingUp)),
        ]);

        Assert.Contains(violations, message => message.Contains("20261201000100_NarrowTag.cs (Up)", StringComparison.Ordinal)
            && message.Contains($"'{index}'", StringComparison.Ordinal));
    }

    /// <summary>
    /// Entre comillas, el caso cuenta: <c>"TENANT"</c> es otro esquema, y <c>IX_Orders_Tag</c> sin comillas es
    /// <c>ix_orders_tag</c>, otro índice que el <c>IX_Orders_Tag</c> de EF; ninguno de los dos pares lo reemplaza.
    /// </summary>
    [Theory]
    [InlineData("""migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS \"TENANT\".\"IX_Orders_Tag\";", suppressTransaction: true); migrationBuilder.Sql("CREATE INDEX CONCURRENTLY \"IX_Orders_Tag\" ON \"TENANT\".\"Orders\" (\"Tag\");", suppressTransaction: true);""")]
    [InlineData("""migrationBuilder.Sql("DROP INDEX CONCURRENTLY IF EXISTS tenant.IX_Orders_Tag;", suppressTransaction: true); migrationBuilder.Sql("CREATE INDEX CONCURRENTLY IX_Orders_Tag ON tenant.\"Orders\" (\"Tag\");", suppressTransaction: true);""")]
    public void Index_guard_keeps_the_case_of_quoted_sql_identifiers(string upBody) =>
        Assert.Empty(FindIndexesReplacedInPlace(
        [
            new MigrationSource("20261201000000_AddTag.cs", AddTag),
            new MigrationSource("20261201000100_AddOtherTag.cs", MigrationWithUp(upBody)),
        ]));

    private const string AddTag = """
        using Microsoft.EntityFrameworkCore.Migrations;

        public partial class AddTag : Migration
        {
            protected override void Up(MigrationBuilder migrationBuilder)
            {
                migrationBuilder.CreateIndex(name: "IX_Orders_Tag", schema: "tenant", table: "Orders", column: "Tag");
            }

            protected override void Down(MigrationBuilder migrationBuilder)
            {
                migrationBuilder.DropIndex(name: "IX_Orders_Tag", schema: "tenant", table: "Orders");
            }
        }
        """;

    private static string MigrationWithUp(string upBody, string members = "") => $$"""
        using Microsoft.EntityFrameworkCore.Migrations;

        public partial class Example : Migration
        {
            {{members}}

            protected override void Up(MigrationBuilder migrationBuilder)
            {
                {{upBody}}
            }

            protected override void Down(MigrationBuilder migrationBuilder)
            {
            }
        }
        """;

    private static bool IsSubjectToSafetyRules(string fileName)
    {
        if (fileName.EndsWith(".Designer.cs", StringComparison.Ordinal))
        {
            return false;
        }

        var match = TimestampedMigration().Match(fileName);
        return match.Success
            && string.CompareOrdinal(match.Groups["ts"].Value, NonBlockingCutoff) > 0
            && !ExemptAfterCutoff.ContainsKey(Path.GetFileNameWithoutExtension(fileName));
    }

    internal static IReadOnlyList<string> FindSafetyViolations(string fileName, string source) =>
        FindSafetyViolations([new MigrationSource(fileName, source)]);

    /// <summary>
    /// Revisa cada migración por separado y, entre todas, que cada restricción que entra con <c>NOT VALID</c> en un
    /// <c>Up</c> tenga su <c>VALIDATE CONSTRAINT</c> en el <c>Up</c> de una migración posterior. El <c>Down</c> que vuelve a
    /// poner una restricción la deja <c>NOT VALID</c>: frena lo que se escribe desde ahí, y validarla va aparte.
    /// </summary>
    internal static IReadOnlyList<string> FindSafetyViolations(IEnumerable<MigrationSource> sources)
    {
        var violations = new List<string>();
        var addedNotValid = new List<(string FileName, ConstraintKey Key)>();
        var validated = new List<(string FileName, ConstraintKey Key)>();
        foreach (var (fileName, source) in sources.OrderBy(item => item.FileName, StringComparer.Ordinal))
        {
            foreach (var migration in MigrationClasses(source))
            {
                var constants = CollectStringConstants(migration);
                if (FindMethod(migration, "Up") is { } up)
                {
                    var scan = ScanMethod(fileName, "Up", up, constants, violations);
                    addedNotValid.AddRange(scan.AddedNotValid.Select(key => (FileName: fileName, Key: key)));
                    validated.AddRange(scan.Validated.Select(key => (FileName: fileName, Key: key)));
                }

                if (FindMethod(migration, "Down") is { } down)
                {
                    ScanMethod(fileName, "Down", down, constants, violations);
                }
            }
        }

        foreach (var (fileName, key) in addedNotValid)
        {
            if (!validated.Exists(item => item.Key == key && string.CompareOrdinal(item.FileName, fileName) > 0))
            {
                violations.Add($"{fileName} (Up): la restricción '{key.Name}' sobre '{key.Table}' entra con NOT VALID y necesita su VALIDATE CONSTRAINT, con suppressTransaction: true, en una migración posterior.");
            }
        }

        return violations;
    }

    /// <summary>
    /// Sigue los índices de las migraciones por esquema y nombre, en su orden: los que crean (<c>CreateIndex</c> o
    /// <c>CREATE INDEX</c>), sueltan (<c>DropIndex</c>, <c>DROP INDEX</c> o la tabla con <c>DropTable</c>) y renombran.
    /// PostgreSQL acota el nombre de un índice al esquema de su tabla: el mismo nombre en otro esquema es otro índice. Como en
    /// PostgreSQL, en el SQL lo que va sin comillas cuenta en minúsculas, y lo que va entre comillas, igual que los nombres de
    /// las operaciones de EF, conserva su caso. En cada
    /// método de una posterior al corte, un índice que estaba, que el método suelta y después vuelve a crear con el mismo
    /// nombre, se reemplazó borrándolo primero. El <c>Up</c> parte de lo que dejaron las anteriores, y el <c>Down</c>, de lo
    /// que deja su <c>Up</c>. Lo que no puede leer no lo sigue: en una posterior al corte, eso ya es violación de
    /// <c>FindSafetyViolations</c>.
    /// </summary>
    internal static IReadOnlyList<string> FindIndexesReplacedInPlace(IEnumerable<MigrationSource> sources)
    {
        var violations = new List<string>();
        var indexes = new Dictionary<string, TableRef>(StringComparer.Ordinal);
        foreach (var (fileName, source) in sources.OrderBy(item => item.FileName, StringComparer.Ordinal))
        {
            var subject = IsSubjectToSafetyRules(fileName);
            foreach (var migration in MigrationClasses(source))
            {
                if (FindMethod(migration, "Up") is not { } up)
                {
                    continue;
                }

                var constants = CollectStringConstants(migration);
                var afterUp = new Dictionary<string, TableRef>(indexes, StringComparer.Ordinal);
                var replaced = TrackIndexes(up, constants, afterUp).Select(index => (Method: "Up", Index: index)).ToList();
                if (FindMethod(migration, "Down") is { } down)
                {
                    replaced.AddRange(TrackIndexes(down, constants, new Dictionary<string, TableRef>(afterUp, StringComparer.Ordinal))
                        .Select(index => (Method: "Down", Index: index)));
                }

                if (subject)
                {
                    violations.AddRange(replaced.Select(item => $"{fileName} ({item.Method}): DROP INDEX y CREATE INDEX de '{item.Index}', que ya existía, lo reemplazan borrándolo primero. El nuevo va con otro nombre, y el viejo sale con DROP INDEX CONCURRENTLY IF EXISTS recién después (migracion.md, punto 3)."));
                }

                indexes = afterUp;
            }
        }

        return violations;
    }

    /// <summary>
    /// Aplica a <paramref name="indexes"/> (esquema.índice → tabla) lo que hace el método y devuelve los que reemplazó
    /// borrándolos primero. Las operaciones de EF llevan el esquema en su posición: <c>CreateIndex(name, table, column,
    /// schema)</c>, <c>DropIndex(name, table, schema)</c>, <c>RenameIndex(name, newName, table, schema)</c> y
    /// <c>DropTable(name, schema)</c>.
    /// </summary>
    private static List<string> TrackIndexes(
        MethodDeclarationSyntax method,
        IReadOnlyDictionary<string, string> classConstants,
        Dictionary<string, TableRef> indexes)
    {
        var constants = MergeLocalConstants(method, classConstants);
        var builder = method.ParameterList.Parameters.FirstOrDefault()?.Identifier.ValueText ?? "migrationBuilder";
        var existing = indexes.Keys.ToHashSet(StringComparer.Ordinal);
        var droppedExisting = new HashSet<string>(StringComparer.Ordinal);
        var replaced = new List<string>();
        foreach (var invocation in method.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(call => call.Expression is MemberAccessExpressionSyntax access && IsBuilder(access.Expression, builder)))
        {
            switch (MethodName(invocation))
            {
                case "CreateIndex" when TryReadStringArg(invocation, constants, 0, "name", out var created)
                    && TryReadSchema(invocation, constants, 3, out var createdSchema):
                    Created(NormalizeEfIdentifier(created), new TableRef(createdSchema, NormalizeEfIdentifier(TryReadStringArg(invocation, constants, 1, "table"))));
                    break;
                case "DropIndex" when TryReadStringArg(invocation, constants, 0, "name", out var dropped)
                    && TryReadSchema(invocation, constants, 2, out var droppedSchema):
                    Dropped(IndexKey(droppedSchema, NormalizeEfIdentifier(dropped)));
                    break;
                case "RenameIndex" when TryReadStringArg(invocation, constants, 0, "name", out var oldName)
                    && TryReadStringArg(invocation, constants, 1, "newName", out var newName)
                    && TryReadSchema(invocation, constants, 3, out var renamedSchema):
                    if (indexes.Remove(IndexKey(renamedSchema, NormalizeEfIdentifier(oldName)), out var renamedTable))
                    {
                        indexes[IndexKey(renamedSchema, NormalizeEfIdentifier(newName))] = renamedTable;
                    }

                    break;
                case "DropTable" when TryReadStringArg(invocation, constants, 0, "name", out var table)
                    && TryReadSchema(invocation, constants, 1, out var tableSchema):
                    var droppedTable = new TableRef(tableSchema, NormalizeEfIdentifier(table));
                    foreach (var index in indexes.Where(pair => pair.Value == droppedTable).Select(pair => pair.Key).ToArray())
                    {
                        indexes.Remove(index);
                    }

                    break;
                case "Sql" when TryReadStringArg(invocation, constants, 0, "sql", out var sql):
                    foreach (var statement in SplitStatements(sql))
                    {
                        foreach (Match drop in DropIndexSql().Matches(statement))
                        {
                            Dropped(SqlIndexKey(drop));
                        }

                        foreach (Match create in CreateIndexSql().Matches(statement))
                        {
                            if (NormalizeSqlIdentifier(create.Groups["idx"].Value) is { Length: > 0 } name)
                            {
                                Created(name, SqlTable(create));
                            }
                        }
                    }

                    break;
            }
        }

        return replaced;

        void Dropped(string key)
        {
            if (indexes.Remove(key) && existing.Contains(key))
            {
                droppedExisting.Add(key);
            }
        }

        // El índice vive en el esquema de su tabla; el nombre y la tabla llegan normalizados por su camino (EF o SQL).
        void Created(string name, TableRef table)
        {
            var key = IndexKey(table.Schema, name);
            if (droppedExisting.Contains(key))
            {
                replaced.Add(key);
            }

            indexes[key] = table;
        }
    }

    private static IEnumerable<ClassDeclarationSyntax> MigrationClasses(string source) =>
        CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .Where(type => type.BaseList?.Types.Any(baseType => baseType.ToString().EndsWith("Migration", StringComparison.Ordinal)) == true);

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

    /// <summary>
    /// Lee el método de arriba abajo, sentencia por sentencia: cada una es una llamada al builder (con sus
    /// <c>.Annotation(...)</c>), un helper que recibe el builder o una sentencia que no lo nombra. Cualquier otra forma de
    /// usar el builder (un <c>if</c>, un <c>for</c>, una lambda, una variable) no se puede seguir y es violación.
    /// </summary>
    private static MethodScan ScanMethod(
        string fileName,
        string methodName,
        MethodDeclarationSyntax method,
        IReadOnlyDictionary<string, string> classConstants,
        List<string> violations)
    {
        var scan = new MethodScan(fileName, methodName, MergeLocalConstants(method, classConstants), violations);
        var builder = method.ParameterList.Parameters.FirstOrDefault()?.Identifier.ValueText ?? "migrationBuilder";
        foreach (var statement in TopLevelStatements(method))
        {
            if (!statement.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(name => IsBuilder(name, builder)))
            {
                continue;
            }

            var invocation = (statement as ExpressionStatementSyntax)?.Expression as InvocationExpressionSyntax
                ?? statement as InvocationExpressionSyntax;
            var chained = new List<InvocationExpressionSyntax>();
            if (invocation is not null && RootBuilderInvocation(invocation, builder, chained) is { } root)
            {
                ScanOperation(scan, root, chained);
            }
            else if (invocation is not null && invocation.ArgumentList.Arguments.Any(argument => IsBuilder(argument.Expression, builder)))
            {
                scan.Add($"helper '{invocation.Expression}'", suppressed: false, StepKind.Ddl);
            }
            else
            {
                scan.Violation($"el guardia no puede leer '{Shorten(statement.ToString())}': cada operación va en su propia sentencia, sin if, for, lambdas ni variables alrededor de {builder}.");
                scan.Add(Shorten(statement.ToString()), suppressed: false, StepKind.Ddl);
            }
        }

        scan.CheckOrder();
        return scan;
    }

    private static IEnumerable<SyntaxNode> TopLevelStatements(MethodDeclarationSyntax method)
    {
        if (method.Body is { } body)
        {
            return [.. body.Statements];
        }

        if (method.ExpressionBody is { } arrow)
        {
            return [arrow.Expression];
        }

        return [];
    }

    private static bool IsBuilder(ExpressionSyntax expression, string builder) =>
        expression is IdentifierNameSyntax name && name.Identifier.ValueText == builder;

    private static InvocationExpressionSyntax? RootBuilderInvocation(
        InvocationExpressionSyntax invocation,
        string builder,
        List<InvocationExpressionSyntax> chained)
    {
        var current = invocation;
        while (current.Expression is MemberAccessExpressionSyntax access)
        {
            if (IsBuilder(access.Expression, builder))
            {
                return current;
            }

            if (access.Expression is not InvocationExpressionSyntax inner)
            {
                return null;
            }

            chained.Add(current);
            current = inner;
        }

        return null;
    }

    private static void ScanOperation(MethodScan scan, InvocationExpressionSyntax invocation, List<InvocationExpressionSyntax> chained)
    {
        var name = MethodName(invocation) ?? "<sin nombre>";
        if (chained.Exists(call => MethodName(call) == "Annotation"
            && TryReadStringArg(call, scan.Constants, 0, "name") == ConcurrentIndexAnnotation))
        {
            scan.Violation($"{name} con la anotación {ConcurrentIndexAnnotation} corre fuera de transacción sin que el guardia lo vea: escribilo con Sql(\"... CONCURRENTLY ...\", suppressTransaction: true).");
        }

        switch (name)
        {
            case "Sql":
                ScanSql(scan, invocation);
                return;

            case "InsertData" or "UpdateData" or "DeleteData":
                scan.Add(name, suppressed: false, StepKind.Data);
                return;

            case "CreateTable":
                if (TryReadTable(scan, invocation, 0, "name", 2, out var created))
                {
                    scan.CreatedTables.Add(created);
                }
                break;

            case "DropTable":
                if (TryReadTable(scan, invocation, 0, "name", 1, out var dropped))
                {
                    scan.DroppedTables.Add(dropped);
                }
                break;

            case "CreateIndex":
                CheckCreateIndexCall(scan, invocation);
                break;

            case "DropIndex":
                CheckDropIndexCall(scan, invocation);
                break;

            case "AddForeignKey" or "AddCheckConstraint":
                CheckAddConstraintCall(scan, name, invocation);
                break;

            case "AddUniqueConstraint" or "AddPrimaryKey":
                CheckAddKeyCall(scan, name, invocation);
                break;

            default:
                if (RlsHelpers.Contains(name))
                {
                    CheckRlsHelper(scan, name, invocation);
                }
                break;
        }

        // Toda operación de EF que no es de datos, y toda extensión que el guardia no conoce, es DDL en transacción.
        scan.Add(name, suppressed: false, StepKind.Ddl);
    }

    private static void CheckRlsHelper(MethodScan scan, string name, InvocationExpressionSyntax invocation)
    {
        if (!TryReadStringArg(invocation, scan.Constants, 0, "schema", out _)
            || !TryReadStringArg(invocation, scan.Constants, 1, "table", out _))
        {
            scan.Violation($"el guardia no puede leer la tabla de {name}: el esquema y la tabla van en literales o constantes.");
        }
    }

    private static void ScanSql(MethodScan scan, InvocationExpressionSyntax invocation)
    {
        var suppressed = ReadSuppressTransaction(scan, invocation);
        if (!TryReadStringArg(invocation, scan.Constants, 0, "sql", out var rawSql))
        {
            scan.Violation($"el guardia no puede leer el SQL de '{Shorten(invocation.ToString())}': va en un literal o en una constante, sin helpers ni valores armados al correr.");
            scan.Add("Sql(?)", suppressed, StepKind.Ddl);
            return;
        }

        if (SqlCommentMarker().IsMatch(rawSql))
        {
            scan.Violation($"el guardia no puede leer el SQL de '{Shorten(invocation.ToString())}': lleva -- o /*, y un comentario SQL puede esconder o partir una sentencia (dentro de un texto entre comillas no es comentario, y el guardia no lo distingue). El comentario va en C#, fuera del string.");
        }

        if (EscapeStringMarker().IsMatch(rawSql))
        {
            scan.Violation($"el guardia no puede leer el SQL de '{Shorten(invocation.ToString())}': lleva un texto E'…', donde la barra invertida escapa la comilla y el guardia no la sigue, así que puede esconderle una sentencia. Va con comillas comunes y la comilla duplicada ('it''s').");
        }

        var statements = SplitStatements(rawSql);
        if (suppressed && statements.Length > 1)
        {
            scan.Violation("una llamada Sql con suppressTransaction: true debe ejecutar una única sentencia SQL: Npgsql corre varias juntas en una transacción implícita (25001 con CONCURRENTLY).");
        }

        foreach (var statement in statements)
        {
            InspectIndexSql(scan, statement, suppressed);
            InspectConstraintSql(scan, statement, suppressed);
            scan.Add(Shorten(statement), suppressed, ReadStatementKind(scan, statement, suppressed), IsRepeatable(statement),
                UniqueIndexBuild().IsMatch(statement));
        }
    }

    /// <summary>
    /// Lo que aguanta correr dos veces, leído en la operación misma: un <c>SET</c> o un <c>RESET</c>; un <c>CREATE INDEX
    /// CONCURRENTLY</c>, cuyo <c>DROP INDEX CONCURRENTLY IF EXISTS</c> previo exige <c>InspectIndexSql</c>; un <c>CREATE</c> o
    /// un <c>DROP</c> con su <c>IF [NOT] EXISTS</c>; un <c>ADD VALUE IF NOT EXISTS</c>; y un <c>ALTER TABLE</c> con todas sus
    /// acciones repetibles. El <c>IF EXISTS</c> de <c>ALTER TABLE IF EXISTS</c> mira solo la tabla, y el de un bloque
    /// <c>DO</c>, una condición: ninguno vuelve repetible lo que hacen.
    /// </summary>
    private static bool IsRepeatable(string statement) =>
        AlterTableHead().Match(statement) is { Success: true, Index: 0 } alter
            ? ReadAlterTableActions(statement, alter.Length).TrueForAll(action => RepeatableAlterTableAction().IsMatch(action.Text))
            : RepeatableStatement().IsMatch(statement);

    private static bool ReadSuppressTransaction(MethodScan scan, InvocationExpressionSyntax invocation)
    {
        var arg = FindArgument(invocation, 1, "suppressTransaction");
        if (arg is null || arg.Expression.IsKind(SyntaxKind.FalseLiteralExpression))
        {
            return false;
        }

        if (arg.Expression.IsKind(SyntaxKind.TrueLiteralExpression))
        {
            return true;
        }

        scan.Violation($"el guardia no puede leer suppressTransaction en '{Shorten(invocation.ToString())}': va true o false, literal.");
        return false;
    }

    private static StepKind ReadStatementKind(MethodScan scan, string statement, bool suppressed)
    {
        var setLocal = SetLocalLockTimeout().Match(statement);
        if (!setLocal.Success)
        {
            if (!suppressed && LockTimeoutChange().IsMatch(statement))
            {
                scan.Violation($"'{Shorten(statement)}' cambia lock_timeout en la parte en transacción y le saca el tope al DDL que sigue: ahí se fija solo con SET LOCAL lock_timeout, de hasta 30 s; SET lock_timeout y RESET lock_timeout van en llamadas suprimidas, en el prefijo.");
            }

            return DataStatement().IsMatch(statement) ? StepKind.Data : StepKind.Ddl;
        }

        if (suppressed)
        {
            scan.Violation("SET LOCAL lock_timeout no aplica con suppressTransaction: true; va como primera sentencia de la parte en transacción, y fuera de ella, SET lock_timeout y RESET lock_timeout en llamadas suprimidas aparte.");
            return StepKind.Data;
        }

        var rawValue = setLocal.Groups["val"].Value.Trim('\'', '"', ' ');
        if (IsValidBoundedTimeout(rawValue))
        {
            return StepKind.LockTimeout;
        }

        scan.Violation($"SET LOCAL lock_timeout inválido o sin tope ('{rawValue}'); fijá un límite positivo de hasta 30 s (por ej. '5s').");
        return StepKind.Data;
    }

    private static void CheckCreateIndexCall(MethodScan scan, InvocationExpressionSyntax invocation)
    {
        var indexName = TryReadStringArg(invocation, scan.Constants, 0, "name") ?? "<sin nombre>";
        if (TryReadTable(scan, invocation, 1, "table", 3, out var table)
            && (scan.CreatedTables.Contains(table) || scan.IsLegacyFormIndexRollback(table, indexName)))
        {
            return;
        }

        scan.Violation($"CreateIndex '{indexName}' sobre tabla existente debe usar Sql(\"DROP INDEX CONCURRENTLY IF EXISTS ...\") + Sql(\"CREATE INDEX CONCURRENTLY ...\"), las dos con suppressTransaction: true, antes de la parte en transacción o en su propia migración.");
    }

    private static void CheckDropIndexCall(MethodScan scan, InvocationExpressionSyntax invocation)
    {
        var indexName = TryReadStringArg(invocation, scan.Constants, 0, "name") ?? "<sin nombre>";
        if (TryReadTable(scan, invocation, 1, "table", 2, out var table)
            && (scan.CreatedTables.Contains(table) || scan.DroppedTables.Contains(table)
                || scan.IsFlowSessionIndexRollback(table, indexName) || scan.IsFormWakeupIndexRollback(table, indexName)
                || scan.IsFormReadingEvidenceIndexRollback(table, indexName)))
        {
            return;
        }

        scan.Violation($"DropIndex '{indexName}' sobre tabla existente debe usar Sql(\"DROP INDEX CONCURRENTLY IF EXISTS ...\", suppressTransaction: true).");
    }

    private static void CheckAddConstraintCall(MethodScan scan, string operation, InvocationExpressionSyntax invocation)
    {
        // AddForeignKey(name, table, column, principalTable, schema, ...) y AddCheckConstraint(name, table, sql, schema).
        if (TryReadTable(scan, invocation, 1, "table", operation == "AddForeignKey" ? 4 : 3, out var table) && scan.CreatedTables.Contains(table))
        {
            return;
        }

        var constraintName = TryReadStringArg(invocation, scan.Constants, 0, "name") ?? "<sin nombre>";
        scan.Violation($"{operation} '{constraintName}' sobre tabla existente debe reemplazarse por SQL en dos migraciones: ADD CONSTRAINT ... NOT VALID en una y VALIDATE CONSTRAINT en la siguiente.");
    }

    private static void CheckAddKeyCall(MethodScan scan, string operation, InvocationExpressionSyntax invocation)
    {
        if (TryReadTable(scan, invocation, 1, "table", 3, out var table) && scan.CreatedTables.Contains(table))
        {
            return;
        }

        var keyName = TryReadStringArg(invocation, scan.Constants, 0, "name") ?? "<sin nombre>";
        scan.Violation($"{operation} '{keyName}' sobre tabla existente construye su índice con la tabla tomada: creá el índice con CREATE UNIQUE INDEX CONCURRENTLY en una migración anterior y adjuntalo con ADD CONSTRAINT ... USING INDEX.");
    }

    private static void InspectIndexSql(MethodScan scan, string statement, bool suppressed)
    {
        foreach (Match match in DropIndexSql().Matches(statement))
        {
            var concurrent = match.Groups["conc"].Success;
            var indexKey = SqlIndexKey(match);
            if (!concurrent || !suppressed)
            {
                scan.Violation($"DROP INDEX '{indexKey}' en SQL debe usar DROP INDEX CONCURRENTLY IF EXISTS con suppressTransaction: true.");
                continue;
            }

            if (match.Groups["ifExists"].Success)
            {
                scan.DroppedIndexesConcurrently.Add(indexKey);
            }
        }

        foreach (Match match in CreateIndexSql().Matches(statement))
        {
            var table = SqlTable(match);
            var concurrent = match.Groups["conc"].Success;
            var indexName = NormalizeSqlIdentifier(match.Groups["idx"].Value);
            var displayName = indexName.Length == 0 ? "<sin nombre>" : indexName;
            var indexKey = IndexKey(table.Schema, indexName);

            if (concurrent && !suppressed)
            {
                scan.Violation($"CREATE INDEX CONCURRENTLY '{displayName}' requiere suppressTransaction: true.");
            }

            if (scan.CreatedTables.Contains(table))
            {
                continue;
            }

            if (!concurrent)
            {
                scan.Violation($"CREATE INDEX '{displayName}' sobre tabla existente '{table}' requiere CONCURRENTLY.");
            }

            if (!suppressed)
            {
                scan.Violation($"CREATE INDEX '{displayName}' sobre tabla existente '{table}' requiere suppressTransaction: true.");
            }

            // El índice vive en el esquema de su tabla: un DROP sin ese esquema lo busca por el search_path y no lo suelta.
            if (indexName.Length == 0)
            {
                scan.Violation($"CREATE INDEX sin nombre sobre tabla existente '{table}': nombralo, para que su DROP INDEX CONCURRENTLY IF EXISTS previo lo suelte si un corte lo deja inválido.");
            }
            else if (!scan.DroppedIndexesConcurrently.Contains(indexKey))
            {
                scan.Violation($"CREATE INDEX CONCURRENTLY '{indexName}' requiere un DROP INDEX CONCURRENTLY IF EXISTS previo de '{indexKey}', con el esquema de la tabla, para reintentos seguros.");
            }
        }
    }

    /// <summary>Cada acción de cada <c>ALTER TABLE</c>, con o sin <c>IF EXISTS</c>, también dentro de un bloque <c>DO</c>.</summary>
    private static void InspectConstraintSql(MethodScan scan, string statement, bool suppressed)
    {
        foreach (Match head in AlterTableHead().Matches(statement))
        {
            var table = SqlTable(head);
            foreach (var action in ReadAlterTableActions(statement, head.Index + head.Length))
            {
                if (AddConstraintAction().Match(action.Text) is { Success: true } add)
                {
                    CheckAddedConstraint(scan, table, NormalizeSqlIdentifier(add.Groups["cname"].Value), action.Clauses, suppressed);
                }
                else if (AddKeyAction().Match(action.Text) is { Success: true } key)
                {
                    CheckAddedKey(scan, table, NormalizeSqlIdentifier(key.Groups["cname"].Value), key.Groups["kind"].Value, action.Text, suppressed);
                }
                else if (ValidateConstraintAction().Match(action.Text) is { Success: true } validate)
                {
                    CheckValidatedConstraint(scan, new ConstraintKey(table, NormalizeSqlIdentifier(validate.Groups["cname"].Value)), suppressed);
                }
                else if (AddColumnAction().IsMatch(action.Text) && ColumnConstraintClause().IsMatch(action.Clauses)
                    && !scan.CreatedTables.Contains(table))
                {
                    scan.Violation($"'{Shorten(action.Text)}' sobre tabla existente '{table}' trae una restricción de columna (UNIQUE, PRIMARY KEY, REFERENCES o CHECK) que recorre la tabla con el bloqueo tomado: la columna va sola y la restricción aparte, con ADD CONSTRAINT ... USING INDEX o NOT VALID y su VALIDATE CONSTRAINT.");
                }
            }
        }
    }

    /// <summary>
    /// <c>NOT VALID</c> se busca en las cláusulas de la acción, con lo que va entre comillas y entre paréntesis tapado: un
    /// <c>'NOT VALID'</c> o la expresión del <c>CHECK</c> no son la cláusula.
    /// </summary>
    private static void CheckAddedConstraint(MethodScan scan, TableRef table, string constraintName, string clauses, bool suppressed)
    {
        var displayName = string.IsNullOrEmpty(constraintName) ? "<sin nombre>" : constraintName;
        CheckConstraintInTransaction(scan, displayName, suppressed);

        if (scan.CreatedTables.Contains(table))
        {
            return;
        }

        if (!NotValidClause().IsMatch(clauses))
        {
            scan.Violation($"restricción '{displayName}' sobre tabla existente '{table}' debe agregarse con NOT VALID.");
        }
        else if (string.IsNullOrEmpty(constraintName))
        {
            scan.Violation($"restricción NOT VALID sobre tabla existente '{table}' debe declarar CONSTRAINT \"Nombre\" para su VALIDATE CONSTRAINT.");
        }
        else
        {
            scan.AddedNotValid.Add(new ConstraintKey(table, constraintName));
        }
    }

    /// <summary>
    /// Una clave <c>UNIQUE</c> o <c>PRIMARY KEY</c> escrita en SQL construye su índice con la tabla tomada, como
    /// <c>AddUniqueConstraint</c>: sobre una tabla existente se adjunta con <c>USING INDEX</c> a un índice único creado antes
    /// con <c>CONCURRENTLY</c> (<c>USING INDEX TABLESPACE</c> es otra cosa: elige dónde construirlo). <c>EXCLUDE</c> no se
    /// puede adjuntar a un índice, así que sobre una tabla existente no tiene forma sin bloqueo.
    /// </summary>
    private static void CheckAddedKey(MethodScan scan, TableRef table, string constraintName, string kind, string action, bool suppressed)
    {
        var displayName = string.IsNullOrEmpty(constraintName) ? "<sin nombre>" : constraintName;
        var keyKind = WhitespaceRun().Replace(kind.ToUpperInvariant(), " ");
        CheckConstraintInTransaction(scan, displayName, suppressed);

        if (scan.CreatedTables.Contains(table) || AttachKeyUsingIndex().IsMatch(action))
        {
            return;
        }

        scan.Violation(keyKind == "EXCLUDE"
            ? $"EXCLUDE '{displayName}' sobre tabla existente '{table}' construye su índice con la tabla tomada, y PostgreSQL no lo deja adjuntar a uno creado con CONCURRENTLY: va sobre una tabla nueva, o como excepción anotada en la guía y en ExemptAfterCutoff."
            : $"{keyKind} '{displayName}' sobre tabla existente '{table}' construye su índice con la tabla tomada: creá el índice con CREATE UNIQUE INDEX CONCURRENTLY en una migración anterior y adjuntalo con ADD CONSTRAINT ... {keyKind} USING INDEX.");
    }

    private static void CheckConstraintInTransaction(MethodScan scan, string displayName, bool suppressed)
    {
        if (suppressed)
        {
            scan.Violation($"ADD CONSTRAINT '{displayName}' va en la parte en transacción, después del SET LOCAL lock_timeout, nunca con suppressTransaction: true: fuera de transacción espera su bloqueo sin tope, y si el bundle se corta antes de anotar la migración, volver a correrla falla porque la restricción ya existe.");
        }
    }

    private static void CheckValidatedConstraint(MethodScan scan, ConstraintKey key, bool suppressed)
    {
        if (scan.AddedNotValid.Contains(key))
        {
            scan.Violation($"VALIDATE CONSTRAINT '{key.Name}' va en una migración posterior a la de su ADD CONSTRAINT ... NOT VALID: en la misma transacción recorre la tabla con el bloqueo fuerte del ADD tomado, y suprimida después deja la migración a medias si algo se corta.");
        }

        if (!suppressed)
        {
            scan.Violation($"VALIDATE CONSTRAINT '{key.Name}' va con suppressTransaction: true, sola o como prefijo de su migración, para no recorrer la tabla con otro bloqueo tomado.");
        }

        scan.Validated.Add(key);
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

            // Una constante local que no se puede leer también tapa a la de la clase: su nombre deja de leerse.
            foreach (var variable in declaration.Declaration.Variables)
            {
                if (variable.Initializer?.Value is { } expr && TryEvaluateString(expr, merged, out var value))
                {
                    merged[variable.Identifier.ValueText] = value;
                }
                else
                {
                    merged.Remove(variable.Identifier.ValueText);
                }
            }
        }

        // Una variable que no es constante y se llama como una constante la tapa: ese nombre deja de leerse en el método.
        foreach (var node in method.DescendantNodes())
        {
            string? declared = node switch
            {
                VariableDeclaratorSyntax { Parent.Parent: not LocalDeclarationStatementSyntax { IsConst: true } } variable => variable.Identifier.ValueText,
                SingleVariableDesignationSyntax designation => designation.Identifier.ValueText,
                ForEachStatementSyntax loop => loop.Identifier.ValueText,
                _ => null,
            };
            if (declared is not null)
            {
                merged.Remove(declared);
            }
        }

        return merged;
    }

    /// <summary>
    /// La tabla de una operación de EF y su esquema, con nombre o en <paramref name="schemaPosition"/>. El esquema omitido
    /// es el de siempre (vacío); uno explícito que no se puede leer es violación y no se toma por ese.
    /// </summary>
    private static bool TryReadTable(
        MethodScan scan,
        InvocationExpressionSyntax invocation,
        int tablePosition,
        string tableParamName,
        int schemaPosition,
        out TableRef table)
    {
        table = default;
        var tableName = TryReadStringArg(invocation, scan.Constants, tablePosition, tableParamName);
        if (string.IsNullOrWhiteSpace(tableName))
        {
            return false;
        }

        if (!TryReadSchema(invocation, scan.Constants, schemaPosition, out var schemaName))
        {
            scan.Violation($"el guardia no puede leer el esquema de '{Shorten(invocation.ToString())}': va en un literal o en una constante.");
            return false;
        }

        table = new TableRef(schemaName, NormalizeEfIdentifier(tableName));
        return true;
    }

    /// <summary>El esquema de una operación de EF, con nombre o en <paramref name="position"/>: vacío si se omitió.</summary>
    private static bool TryReadSchema(
        InvocationExpressionSyntax invocation,
        IReadOnlyDictionary<string, string> constants,
        int position,
        out string schemaName)
    {
        schemaName = string.Empty;
        if (FindArgument(invocation, position, "schema") is not { } argument)
        {
            return true;
        }

        if (!TryEvaluateString(argument.Expression, constants, out var value))
        {
            return false;
        }

        schemaName = NormalizeEfIdentifier(value);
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
        if (FindArgument(invocation, positionalIndex, paramName) is { } arg)
        {
            return TryEvaluateString(arg.Expression, constants, out value);
        }

        value = string.Empty;
        return false;
    }

    /// <summary>El argumento <paramref name="paramName"/>, con nombre o en su posición; <c>null</c> si se omitió.</summary>
    private static ArgumentSyntax? FindArgument(InvocationExpressionSyntax invocation, int positionalIndex, string paramName)
    {
        var args = invocation.ArgumentList.Arguments;
        return args.FirstOrDefault(arg => arg.NameColon?.Name.Identifier.ValueText == paramName)
            ?? (positionalIndex >= 0 && positionalIndex < args.Count && args[positionalIndex].NameColon is null ? args[positionalIndex] : null);
    }

    /// <summary>Un literal, una constante, una suma de esas o una interpolación de esas; lo demás no se puede leer.</summary>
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
            case ParenthesizedExpressionSyntax parenthesized:
                return TryEvaluateString(parenthesized.Expression, constants, out value);
            case BinaryExpressionSyntax add when add.IsKind(SyntaxKind.AddExpression)
                && TryEvaluateString(add.Left, constants, out var left)
                && TryEvaluateString(add.Right, constants, out var right):
                value = left + right;
                return true;
            case InterpolatedStringExpressionSyntax interpolated:
                return TryEvaluateInterpolation(interpolated, constants, out value);
            default:
                value = string.Empty;
                return false;
        }
    }

    private static bool TryEvaluateInterpolation(
        InterpolatedStringExpressionSyntax interpolated,
        IReadOnlyDictionary<string, string> constants,
        out string value)
    {
        var parts = new List<string>();
        foreach (var content in interpolated.Contents)
        {
            if (content is InterpolatedStringTextSyntax text)
            {
                parts.Add(text.TextToken.ValueText);
            }
            else if (content is InterpolationSyntax { AlignmentClause: null, FormatClause: null } hole
                && TryEvaluateString(hole.Expression, constants, out var piece))
            {
                parts.Add(piece);
            }
            else
            {
                value = string.Empty;
                return false;
            }
        }

        value = string.Concat(parts);
        return true;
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

    /// <summary>Si en <paramref name="index"/> empieza un texto entre comillas o un cuerpo <c>$tag$ … $tag$</c>, dónde termina.</summary>
    private static int SkipQuoted(string sql, int index)
    {
        var current = sql[index];
        if (current is '\'' or '"')
        {
            var close = sql.IndexOf(current, index + 1);
            return close < 0 ? sql.Length : close + 1;
        }

        if (current == '$' && DollarQuoteTag().Match(sql, index) is { Success: true } tag)
        {
            var close = sql.IndexOf(tag.Value, index + tag.Length, StringComparison.Ordinal);
            return close < 0 ? sql.Length : close + tag.Length;
        }

        return index;
    }

    /// <summary>Corta en cada <c>;</c> fuera de comillas y de cuerpos <c>$tag$ … $tag$</c> (funciones y bloques <c>DO</c>).</summary>
    private static string[] SplitStatements(string sql)
    {
        var statements = new List<string>();
        var start = 0;
        var index = 0;
        while (index < sql.Length)
        {
            var skipped = SkipQuoted(sql, index);
            if (skipped != index)
            {
                index = skipped;
                continue;
            }

            if (sql[index] == ';')
            {
                AddStatement(sql[start..index]);
                start = index + 1;
            }

            index++;
        }

        AddStatement(sql[start..]);
        return [.. statements];

        void AddStatement(string part)
        {
            var trimmed = part.Trim();
            if (trimmed.Length > 0)
            {
                statements.Add(trimmed);
            }
        }
    }

    /// <summary>
    /// Las acciones de un <c>ALTER TABLE</c> que empiezan en <paramref name="start"/>: los tramos entre comas fuera de
    /// paréntesis y de comillas, hasta el <c>;</c> que lo cierra dentro de un bloque <c>DO</c> o hasta el final. Cada una
    /// trae también sus cláusulas: el mismo texto con lo que va entre comillas y entre paréntesis tapado con espacios.
    /// </summary>
    private static List<AlterTableAction> ReadAlterTableActions(string sql, int start)
    {
        var actions = new List<AlterTableAction>();
        var clauses = new StringBuilder();
        var actionStart = start;
        var depth = 0;
        var index = start;
        while (index < sql.Length && sql[index] != ';')
        {
            var skipped = SkipQuoted(sql, index);
            if (skipped != index)
            {
                clauses.Append(' ', skipped - index);
                index = skipped;
                continue;
            }

            var current = sql[index];
            if (current == '(')
            {
                depth++;
            }
            else if (current == ')')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (current == ',' && depth == 0)
            {
                AddAction(index);
                actionStart = index + 1;
                index++;
                continue;
            }

            clauses.Append(depth == 0 && current != ')' ? current : ' ');
            index++;
        }

        AddAction(index);
        return actions;

        void AddAction(int end)
        {
            actions.Add(new AlterTableAction(sql[actionStart..end].Trim(), clauses.ToString()));
            clauses.Clear();
        }
    }

    private static string Shorten(string text)
    {
        var line = text.Trim().Split('\n')[0].Trim();
        return line.Length <= 90 ? line : string.Concat(line.AsSpan(0, 90), "…");
    }

    /// <summary>
    /// Un nombre de una operación de EF (<c>CreateIndex(name: ..., schema: ...)</c> y las demás): EF lo pone entre comillas,
    /// así que PostgreSQL conserva su caso.
    /// </summary>
    private static string NormalizeEfIdentifier(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().Trim('"');

    /// <summary>
    /// Un identificador del SQL crudo, como lo guarda PostgreSQL: sin comillas va en minúsculas; entre comillas pierde las
    /// comillas, conserva el caso y cada <c>""</c> es una comilla. El que falta, como el esquema omitido, queda vacío.
    /// </summary>
    private static string NormalizeSqlIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmed = value.Trim();
        return trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"'
            ? trimmed[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal)
            : trimmed.ToLowerInvariant();
    }

    /// <summary>El índice de un <c>DROP INDEX</c> o un <c>CREATE INDEX</c> del SQL, con el esquema que escribió.</summary>
    private static string SqlIndexKey(Match match) =>
        IndexKey(NormalizeSqlIdentifier(match.Groups["schema"].Value), NormalizeSqlIdentifier(match.Groups["idx"].Value));

    /// <summary>La tabla de un <c>CREATE INDEX ... ON</c> o un <c>ALTER TABLE</c> del SQL.</summary>
    private static TableRef SqlTable(Match match) =>
        new(NormalizeSqlIdentifier(match.Groups["schema"].Value), NormalizeSqlIdentifier(match.Groups["table"].Value));

    /// <summary>La clave de un índice con su esquema y su nombre ya normalizados: el esquema vacío es el de siempre.</summary>
    private static string IndexKey(string schema, string index) =>
        string.IsNullOrEmpty(schema) ? index : $"{schema}.{index}";

    internal readonly record struct MigrationSource(string FileName, string Source);

    private readonly record struct TableRef(string Schema, string Table)
    {
        public override string ToString() => string.IsNullOrEmpty(Schema) ? Table : $"{Schema}.{Table}";
    }

    private readonly record struct ConstraintKey(TableRef Table, string Name);

    private readonly record struct AlterTableAction(string Text, string Clauses);

    private enum StepKind
    {
        LockTimeout,
        Ddl,
        Data,
    }

    private sealed record Step(string Label, bool Suppressed, StepKind Kind, bool Repeatable, bool UniqueIndexBuild);

    /// <summary>Lo que el guardia leyó de un <c>Up</c> o un <c>Down</c>, en orden, y las reglas que dependen de ese orden.</summary>
    private sealed class MethodScan(
        string fileName,
        string methodName,
        IReadOnlyDictionary<string, string> constants,
        List<string> violations)
    {
        private readonly List<Step> _steps = [];

        public IReadOnlyDictionary<string, string> Constants => constants;

        public HashSet<TableRef> CreatedTables { get; } = [];

        public HashSet<TableRef> DroppedTables { get; } = [];

        public HashSet<string> DroppedIndexesConcurrently { get; } = new(StringComparer.Ordinal);

        public HashSet<ConstraintKey> AddedNotValid { get; } = [];

        public HashSet<ConstraintKey> Validated { get; } = [];

        // Se conserva el índice si el Down se niega con una recepción activa. La tabla ya está bloqueada.
        public bool IsFlowSessionIndexRollback(TableRef table, string indexName) =>
            fileName == "20261210004250_WhatsAppFlowSessionFiles.cs" && methodName == "Down"
            && table == new TableRef("tenant", "WhatsAppFlowSessions") && indexName == "IX_WhatsAppFlowSessions_OpenBinding";

        // La guarda ya tomó las tablas para que volver a crear los índices anteriores sea una sola operación atómica.
        public bool IsLegacyFormIndexRollback(TableRef table, string indexName) =>
            fileName == "20261212141800_EnableFormRecordCorrections.cs" && methodName == "Down"
            && ((table == new TableRef("tenant", "FormRecords") && indexName == "IX_FormRecords_TenantId_DefinitionId_Number")
                || (table == new TableRef("tenant", "FormRecordFiles") && indexName == "IX_FormRecordFiles_TenantId_FileId"));

        public bool IsFormWakeupIndexRollback(TableRef table, string indexName) =>
            fileName == "20261212141900_FormActionWakeupDiscovery.cs" && methodName == "Down"
            && table == new TableRef("tenant", "FormActionExecutions") && indexName == "IX_FormActionExecutions_StalledNoticeReady";

        // La guarda de la evidencia ya tomó la tabla. Si se niega, el índice sigue disponible.
        public bool IsFormReadingEvidenceIndexRollback(TableRef table, string indexName) =>
            fileName == "20261212145203_FormReadingEvidence.cs" && methodName == "Down"
            && table == new TableRef("tenant", "FormDocuments") && indexName == "IX_FormDocuments_ReadingEvidence";

        public void Violation(string message) => violations.Add($"{fileName} ({methodName}): {message}");

        public void Add(string label, bool suppressed, StepKind kind, bool repeatable = false, bool uniqueIndexBuild = false) =>
            _steps.Add(new Step(label, suppressed, kind, repeatable, uniqueIndexBuild));

        /// <summary>
        /// Lo suprimido va antes de la primera sentencia en transacción y es repetible si el método tiene algo más; cada
        /// tramo en transacción con DDL empieza con <c>SET LOCAL lock_timeout</c>.
        /// </summary>
        public void CheckOrder()
        {
            Step? firstTransactional = null;
            var mixed = false;
            var hasTransactional = _steps.Exists(step => !step.Suppressed);
            var segment = new List<Step>();
            foreach (var step in _steps)
            {
                if (!step.Suppressed)
                {
                    firstTransactional ??= step;
                    segment.Add(step);
                    continue;
                }

                CheckLockTimeout(segment);
                segment.Clear();
                if (firstTransactional is not null && !mixed)
                {
                    mixed = true;
                    Violation($"'{step.Label}' va con suppressTransaction: true después de '{firstTransactional.Label}', que corre en transacción: EF confirma esa transacción antes de la sentencia suprimida y abre otra para lo que sigue, así que si algo se corta la migración queda a medias, sin anotar, y no se puede volver a correr (NonTransactionalMigrationOperationWarning). Lo suprimido va solo, en su propia migración, o como prefijo repetible antes de la parte en transacción.");
                }

                if (step.UniqueIndexBuild && hasTransactional)
                {
                    Violation($"'{step.Label}' construye un índice único fuera de transacción en una migración que tiene parte en transacción: si esa parte se corta, el reintento borra con su DROP INDEX CONCURRENTLY IF EXISTS un índice único que ya era válido, y un duplicado que entre en ese momento impide volver a crearlo. El índice único va solo, en su propia migración (migracion.md, punto 3).");
                }

                if (!step.Repeatable && _steps.Count > 1)
                {
                    Violation($"'{step.Label}' va fuera de transacción y no es repetible: si algo después se corta, volver a correr la migración falla acá. Usá IF EXISTS / IF NOT EXISTS (o el par DROP INDEX CONCURRENTLY IF EXISTS + CREATE INDEX CONCURRENTLY), o dejala sola en su migración.");
                }
            }

            CheckLockTimeout(segment);
        }

        private void CheckLockTimeout(List<Step> segment)
        {
            var firstDdl = segment.Find(step => step.Kind == StepKind.Ddl);
            if (firstDdl is null || segment[0].Kind == StepKind.LockTimeout)
            {
                return;
            }

            Violation(segment.Exists(step => step.Kind == StepKind.LockTimeout)
                ? $"SET LOCAL lock_timeout tiene que ser la primera sentencia de la parte en transacción, antes de '{segment[0].Label}'."
                : $"'{firstDdl.Label}' corre en transacción sin SET LOCAL lock_timeout como primera sentencia: todo DDL lo lleva, también sobre una tabla nueva, porque CREATE TABLE ... REFERENCES toma SHARE ROW EXCLUSIVE sobre la tabla referida.");
        }
    }

    [GeneratedRegex(@"^(?<ts>\d{14})_\w+\.cs$")]
    private static partial Regex TimestampedMigration();

    [GeneratedRegex(@"Sql\(\s*""{3}(?<sql>.*?)""{3}", RegexOptions.Singleline)]
    private static partial Regex RawSql();

    // Un comentario SQL, o lo que lo parece dentro de un texto entre comillas: el guardia no lo distingue y lo rechaza.
    [GeneratedRegex(@"--|/\*", RegexOptions.CultureInvariant)]
    private static partial Regex SqlCommentMarker();

    // El comienzo de un texto E'…': una E suelta pegada a la comilla. Después de una comilla no lo es ('E' es un texto común,
    // y dos textos pegados no son SQL válido); lo que lo parece al final de un texto ('Plan E'), el guardia no lo distingue.
    [GeneratedRegex(@"(?<![\w$'])[Ee]'", RegexOptions.CultureInvariant)]
    private static partial Regex EscapeStringMarker();

    [GeneratedRegex(@"\G\$(?:[A-Za-z_][A-Za-z0-9_]*)?\$", RegexOptions.CultureInvariant)]
    private static partial Regex DollarQuoteTag();

    [GeneratedRegex(@"^SET\s+LOCAL\s+lock_timeout\s*(?:=|\bTO\b)\s*(?<val>'[^']*'|\d+\w*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SetLocalLockTimeout();

    [GeneratedRegex(@"^(?:SELECT|INSERT|UPDATE|DELETE|WITH|VALUES|SET|RESET|SHOW)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DataStatement();

    // Lo que cambia lock_timeout fuera del SET LOCAL válido: SET, SET SESSION, RESET, set_config o RESET ALL.
    [GeneratedRegex(@"\block_timeout\b|^RESET\s+ALL\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LockTimeoutChange();

    // Un índice único: va solo en su migración, nunca como prefijo de una parte en transacción (CheckOrder).
    [GeneratedRegex(@"^CREATE\s+UNIQUE\s+INDEX\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UniqueIndexBuild();

    // Las operaciones repetibles fuera de ALTER TABLE, que se lee por acción (IsRepeatable).
    [GeneratedRegex(@"^(?:SET|RESET)\b|^CREATE\s+(?:UNIQUE\s+)?INDEX\s+CONCURRENTLY\b|^(?:CREATE|DROP)\s+(?:\w+\s+){1,3}?IF\s+(?:NOT\s+)?EXISTS\b|^ALTER\s+TYPE\s+\S+\s+ADD\s+VALUE\s+IF\s+NOT\s+EXISTS\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RepeatableStatement();

    // Una acción de ALTER TABLE que aguanta correr dos veces: VALIDATE CONSTRAINT no hace nada si ya está validada.
    [GeneratedRegex(@"^(?:ADD\s+(?:COLUMN\s+)?IF\s+NOT\s+EXISTS|DROP\s+(?:COLUMN\s+|CONSTRAINT\s+)?IF\s+EXISTS|VALIDATE\s+CONSTRAINT)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RepeatableAlterTableAction();

    [GeneratedRegex(@"^(?<num>\d+)(?<unit>ms|s|min)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TimeoutValue();

    [GeneratedRegex(@"\bDROP\s+INDEX\s+(?<conc>CONCURRENTLY\s+)?(?<ifExists>IF\s+EXISTS\s+)?(?:(?<schema>""(?:[^""]|"""")+""|\w+)\.)?(?<idx>""(?:[^""]|"""")+""|\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DropIndexSql();

    // El nombre es opcional: CREATE INDEX ON tabla (...) también construye un índice, con un nombre que pone PostgreSQL.
    [GeneratedRegex(@"\bCREATE\s+(?:UNIQUE\s+)?INDEX\s+(?<conc>CONCURRENTLY\s+)?(?:IF\s+NOT\s+EXISTS\s+)?(?:(?<idx>""(?:[^""]|"""")+""|\w+)\s+)?ON\s+(?:ONLY\s+)?(?:(?<schema>""(?:[^""]|"""")+""|\w+)\.)?(?<table>""(?:[^""]|"""")+""|\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateIndexSql();

    // La cabeza de un ALTER TABLE, con o sin IF EXISTS; sus acciones las corta ReadAlterTableActions.
    [GeneratedRegex(@"\bALTER\s+TABLE\s+(?:IF\s+EXISTS\s+)?(?:ONLY\s+)?(?:(?<schema>""(?:[^""]|"""")+""|\w+)\.)?(?<table>""(?:[^""]|"""")+""|\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AlterTableHead();

    [GeneratedRegex(@"^ADD\s+(?:CONSTRAINT\s+(?<cname>""(?:[^""]|"""")+""|\w+)\s+)?(?:FOREIGN\s+KEY|CHECK)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AddConstraintAction();

    // Una clave que construye su índice (UNIQUE, PRIMARY KEY) o una exclusión, escrita como restricción de tabla; su nombre,
    // como en AddConstraintAction, puede traer comillas escapadas ("AK_Orders""Code").
    [GeneratedRegex(@"^ADD\s+(?:CONSTRAINT\s+(?<cname>""(?:[^""]|"""")+""|\w+)\s+)?(?<kind>UNIQUE|PRIMARY\s+KEY|EXCLUDE)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AddKeyAction();

    // La clave que se adjunta a un índice que ya existe: USING INDEX justo después de UNIQUE o PRIMARY KEY, sin columnas.
    [GeneratedRegex(@"^ADD\s+(?:CONSTRAINT\s+(?:""(?:[^""]|"""")+""|\w+)\s+)?(?:UNIQUE|PRIMARY\s+KEY)\s+USING\s+INDEX\s+(?!TABLESPACE\b)\S", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AttachKeyUsingIndex();

    // ADD [COLUMN]: cualquier ADD que no empiece una restricción de tabla.
    [GeneratedRegex(@"^ADD\s+(?!CONSTRAINT\b|UNIQUE\b|PRIMARY\b|CHECK\b|FOREIGN\b|EXCLUDE\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AddColumnAction();

    // Una restricción de columna, leída en las cláusulas de la acción (con comillas y paréntesis tapados).
    [GeneratedRegex(@"\b(?:UNIQUE|PRIMARY\s+KEY|REFERENCES|CHECK)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ColumnConstraintClause();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRun();

    [GeneratedRegex(@"\bNOT\s+VALID\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotValidClause();

    [GeneratedRegex(@"^VALIDATE\s+CONSTRAINT\s+(?<cname>""(?:[^""]|"""")+""|\w+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ValidateConstraintAction();
}
