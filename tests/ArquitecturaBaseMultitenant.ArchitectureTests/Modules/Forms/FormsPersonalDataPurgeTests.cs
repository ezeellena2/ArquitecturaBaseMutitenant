using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace ArquitecturaBaseMultitenant.ArchitectureTests.Modules.Forms;

/// <summary>
/// ADR 0062 §4 para Formularios: cada tabla del módulo con datos personales nombra quién la purga o por qué se conserva, con el
/// criterio de <see cref="PersonalDataPurgeTests"/>, que arma solo el modelo del núcleo. Este arma el del núcleo con el aporte de
/// <c>FormsModelContributor</c> y mira solo las tablas que suma. Empieza con las pistas del núcleo; una etapa de Forms suma las
/// suyas cuando una columna guarda datos de una persona sin decirlo en su nombre.
/// </summary>
public sealed class FormsPersonalDataPurgeTests
{
    private const string FormsContributor = "FormsModelContributor";

    private static readonly string[] PersonalColumns =
    [
        "Email", "Phone", "Destination", "Identifier", "IpAddress", "Address", "UserAgent", "UserName", "DisplayName",
        "FullName", "Contact", "Recipient", "ProviderKey", "Subject", "Protected", "UserId", "TextValue",
        // E16 (B5): los valores de los datos de las personas son de una persona y ninguna otra columna lo dice.
        "MemberId",
    ];

    /// <summary>Quién purga cada tabla, o por qué se conserva.</summary>
    private static readonly Dictionary<string, Retained> Retention = new(StringComparer.Ordinal)
    {
        ["tenant.FormWorkLeases"] = Kept("la barrera de archivos de una persona (C11): se suelta al terminar y, si el proceso se cae, vence sola a los dos minutos"),
        ["tenant.FormDashboardSettings"] = Purged("AccountDeletionRunner", "los ajustes personales del tablero (E15, B9): la baja de la cuenta los borra en cada organización con FormsAccountDeletionParticipant"),
        ["tenant.FormOrganizationSettings"] = Kept("el tope de archivo pertenece a la organización; conserva la autoría, como la auditoría"),
        ["platform.FormPlatformSettings"] = Kept("el tope global de archivo conserva la autoría del operador, como la auditoría de Plataforma"),
        ["platform.FormTemplates"] = Kept("la plantilla global conserva la autoría de sus cambios y su retiro, como la auditoría de Plataforma"),
        ["platform.FormTemplateVersions"] = Kept("la versión sellada conserva la atribución al operador que la publicó, como la auditoría de Plataforma"),
        ["platform.FormTemplateCategories"] = Kept("la clasificación global conserva la autoría de sus cambios, como la auditoría de Plataforma"),
        ["tenant.FormVersions"] = Kept("la versión sellada del formulario (E14): conserva el id de quien la publicó, como la auditoría"),
        ["tenant.FormDefinitionStates"] = Kept("la fila de estado del formulario (E17): conserva el id de quien lo dio de baja, como la autoría de las versiones y las publicaciones; si la cuenta ya no tiene nombre, el detalle dice «Persona sin información»"),
        ["tenant.FormPublications"] = Kept("la publicación del formulario (E14): conserva los ids de quién la pidió o resolvió, como la auditoría"),
        ["tenant.FormRecords"] = Kept("la respuesta se conserva (decisión 23). FormsAccountDeletionParticipant quita RespondentUserId y LocationAccountId cuando corresponden a la cuenta dada de baja. CorrectedByUserId y VoidedByUserId conservan la autoría"),
        ["tenant.FormRuleSets"] = Kept("la revisión sellada de las reglas conserva la autoría igual que las versiones"),
        ["tenant.FormMissingTopics"] = Purged("AccountDeletionRunner", "FormsAccountDeletionParticipant limpia la cuenta revisora y su clave de orden, y conserva el tema agregado"),
        ["tenant.FormSuggestionSets"] = Kept("la revisión sellada de las sugerencias conserva el id de su autor igual que las revisiones de reglas"),
        ["tenant.FormSuggestionTargets"] = Kept("el destino es un id técnico de formulario en el grafo de sugerencias y no identifica a una persona"),
        ["tenant.FormPdfDesigns"] = Kept("la revisión sellada de un diseño conserva la autoría igual que las versiones"),
        ["tenant.FormApprovalTasks"] = Kept("la decisión y el pase desde un documento conservan la autoría para la actividad y la auditoría"),
        ["tenant.FormDocumentCorrections"] = Kept("cada corrección queda cifrada con el documento y cae en cascada al purgarlo; la atribución sigue la auditoría"),
        ["tenant.FormCatalogs"] = Kept("la propuesta conserva el id de quien la pidió, como la autoría auditada; el nombre de una cuenta borrada no se guarda en el catálogo"),
        ["tenant.FormAuthoringOutcomes"] = Purged("AccountDeletionRunner", "FormsAccountDeletionParticipant quita el id de quien pidió la propuesta y conserva el recibo sin esa atribución"),
        ["tenant.FormActionExecutions"] = Kept("la ejecución y la autoría del último pedido de reintento se conservan para la actividad y la auditoría"),
        ["tenant.FormActionDeliveryEvents"] = Kept("la actividad conserva la referencia técnica al envío y el id de quien revisó o pidió un reintento, como la auditoría"),
        ["tenant.FormActionRecipients"] = Purged("AccountDeletionRunner", "FormsAccountDeletionParticipant limpia el destinatario, su dirección y texto. Quita también la ubicación atribuida a esa cuenta en avisos para otra persona y retira las entregas pendientes. La ejecución se conserva"),
        ["tenant.FormRecordDocuments"] = Purged("AccountDeletionRunner", "la baja retira el vínculo y el uso del archivo que copió la ubicación atribuida a la cuenta"),
        ["tenant.FormDocuments"] = Purged("AccountDeletionRunner", "FormDocumentAccountDeletionParticipant borra los documentos sin respuesta de esa cuenta y libera su vínculo. Si la respuesta lo conserva, quita el remitente y el texto de búsqueda."),
        ["tenant.FormRecordValues"] = Kept("los valores de la respuesta se conservan (decisión 23). FormsAccountDeletionParticipant elimina las coordenadas de tipo Location guardadas en NumberValue si pertenecen a la cuenta dada de baja"),
        ["tenant.FormRecordRowValues"] = Purged("AccountDeletionRunner", "los valores sellados de los ítems se conservan con la respuesta (decisión 23); FormsAccountDeletionParticipant borra el nombre y el detalle de la persona de Miembros elegida en un ítem si es la cuenta dada de baja"),
        ["tenant.FormRecordFiles"] = Kept("los archivos de la respuesta se conservan junto con la respuesta (decisión 23)"),
        ["tenant.FormPersonDataValues"] = Purged("AccountDeletionRunner", "los valores de los datos de una persona (E16, B5): los borra el fin de la membresía con FormsMembershipEndParticipant, al sacarla de la organización, al revocar la invitación de quien no entró y en la baja de la cuenta"),
        ["platform.FormPublicationWorks"] = Kept("el descubrimiento técnico de una publicación (E14): sin contenido de negocio, conserva el id del actor como la auditoría"),
    };

    [Fact]
    public void Every_forms_table_with_personal_data_names_who_purges_it_or_why_it_is_kept()
    {
        var personal = PersonalTables();

        // El detector ve las tablas del módulo y sus columnas: si dejara de verlas, el control pasaría en silencio.
        Assert.Contains("UserId", personal["tenant.FormWorkLeases"]);
        Assert.Contains("Proposal", personal["tenant.FormCatalogs"]);
        Assert.Contains("TextValue", personal["tenant.FormRecordValues"]);
        Assert.Contains("NumberValue", personal["tenant.FormRecordValues"]);
        Assert.Contains("FileId", personal["tenant.FormRecordFiles"]);
        Assert.Contains("LocationAccountId", personal["tenant.FormRecords"]);
        Assert.Contains("Read", personal["tenant.FormDocuments"]);
        Assert.Contains("MemberId", personal["tenant.FormPersonDataValues"]);
        Assert.Contains("DeactivatedByUserId", personal["tenant.FormDefinitionStates"]);

        string[] unnamed = [.. personal.Keys.Except(Retention.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(table => $"{table}: {string.Join(", ", personal[table])}")];
        Assert.True(unnamed.Length == 0, string.Join(Environment.NewLine, unnamed));
        Assert.Empty(Retention.Keys.Except(personal.Keys, StringComparer.Ordinal));
        Assert.All(Retention.Values, retained => Assert.False(string.IsNullOrWhiteSpace(retained.Why)));

        // Quien purga existe: un trabajo de fondo de Infrastructure, por su nombre, o un trigger de la base.
        var workers = typeof(ApplicationDbContext).Assembly.GetTypes().Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
        string[] missing = [.. Retention.Values.Select(retained => retained.PurgedBy).OfType<string>()
            .Where(purger => !purger.StartsWith("trigger ", StringComparison.Ordinal) && !workers.Contains(purger))];
        Assert.True(missing.Length == 0, string.Join(", ", missing));
    }

    /// <summary>Las tablas que el aporte de Formularios suma al modelo del núcleo.</summary>
    private static Dictionary<string, string[]> PersonalTables()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=architecture_guard");
        options.UseOpenIddict<Guid>();
        var forms = Assert.Single(PersistenceModelContributors.Discover(), contributor => contributor.GetType().Name == FormsContributor);
        using var core = new ApplicationDbContext(options.Options, new NoTenantContext(), []);
        using var withForms = new ApplicationDbContext(options.Options, new NoTenantContext(), [forms]);
        var coreTables = core.Model.GetEntityTypes().Select(TableOf).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var formsTables = withForms.Model.GetEntityTypes().Where(entity => TableOf(entity) is { } table && !coreTables.Contains(table)).ToArray();
        Assert.NotEmpty(formsTables);
        return formsTables
            .GroupBy(entity => TableOf(entity)!, StringComparer.Ordinal)
            .Select(table => (Table: table.Key, Columns: table
                .SelectMany(ColumnsOf)
                .Where(name => PersonalColumns.Any(hint => name.Contains(hint, StringComparison.Ordinal))
                    || ((table.Key is "tenant.FormOrganizationSettings" or "platform.FormPlatformSettings") && name is "CreatedBy" or "ModifiedBy")
                    || ((table.Key is "platform.FormTemplates" or "platform.FormTemplateCategories" or "platform.FormTemplateVersions")
                        && name is "CreatedBy" or "ModifiedBy" or "PublishedBy")
                    || ((table.Key is "tenant.FormRecords" or "tenant.FormRecordDocuments" or "tenant.FormActionRecipients") && name == "LocationAccountId")
                    || (table.Key == "tenant.FormRecordFiles" && name == "FileId")
                    || (table.Key == "tenant.FormDocuments" && name is "Read" or "Proposed" or "SearchText" or "FileId")
                    || (table.Key == "tenant.FormCatalogs" && name == "Proposal")
                    || (table.Key == "tenant.FormRecordValues" && name == "NumberValue"))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray()))
            .Where(table => table.Columns.Length > 0)
            .ToDictionary(table => table.Table, table => table.Columns, StringComparer.Ordinal);
    }

    private static string? TableOf(IEntityType entity) =>
        entity.GetTableName() is { } table ? $"{entity.GetSchema()}.{table}" : null;

    // Las columnas de las propiedades comunes y de las complejas, también las anidadas, con su nombre en la tabla.
    private static IEnumerable<string> ColumnsOf(ITypeBase type) =>
        type.GetProperties().Select(property => property.GetColumnName())
            .Concat(type.GetComplexProperties().SelectMany(complex => ColumnsOf(complex.ComplexType)));

    private static Retained Kept(string why) => new(null, why);

    private static Retained Purged(string purger, string why) => new(purger, why);

    /// <param name="PurgedBy">Quién la purga, o null si se conserva.</param>
    /// <param name="Why">Qué borra y cuándo, o por qué se conserva.</param>
    private sealed record Retained(string? PurgedBy, string Why);

    private sealed class NoTenantContext : ITenantContext
    {
        public Guid? TenantId => null;

        public TenantKind? TenantKind => null;

        public Guid RequiredTenantId => throw new NotSupportedException();
    }
}
