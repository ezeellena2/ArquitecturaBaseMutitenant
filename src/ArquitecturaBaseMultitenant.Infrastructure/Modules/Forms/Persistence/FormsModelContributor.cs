using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence;

/// <summary>
/// Las tablas de Formularios (E12 a E16): las de negocio, también los datos de las personas y sus valores (E16), son privadas de
/// la organización (<c>tenant</c>) y las dos técnicas de
/// descubrimiento y tope de consultas a Meta viven en <c>platform</c>.
/// </summary>
internal sealed class FormsModelContributor : IPersistenceModelContributor
{
    public string ConfigurationNamespace => typeof(Configurations.FormCatalogConfiguration).Namespace!;
    public IReadOnlyDictionary<Type, string> GlobalEntities { get; } = new Dictionary<Type, string>
    {
        [typeof(FormPublicationWork)] = Schemas.Platform,
        [typeof(FormMetaCallCounter)] = Schemas.Platform,
        [typeof(FormBankEntity)] = Schemas.Platform,
        [typeof(FormPlatformSettings)] = Schemas.Platform,
        [typeof(FormTemplate)] = Schemas.Platform,
        [typeof(FormTemplateCategory)] = Schemas.Platform,
        [typeof(FormTemplateVersion)] = Schemas.Platform,
        [typeof(FormTemplateUsage)] = Schemas.Platform,
    };
    public void Configure(ModelBuilder builder) => builder.ApplyConfigurationsFromAssembly(GetType().Assembly,
        type => type.Namespace == ConfigurationNamespace);
}
