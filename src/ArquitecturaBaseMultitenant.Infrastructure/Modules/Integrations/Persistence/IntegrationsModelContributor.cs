using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence;

internal sealed class IntegrationsModelContributor : IPersistenceModelContributor
{
    public string ConfigurationNamespace => typeof(Configurations.IntegrationCredentialConfiguration).Namespace!;

    public IReadOnlyDictionary<Type, string> GlobalEntities { get; } =
        new Dictionary<Type, string> { [typeof(IntegrationCredentialSecret)] = Schemas.Identity };

    public void Configure(ModelBuilder builder) => builder.ApplyConfigurationsFromAssembly(GetType().Assembly,
        type => type.Namespace == ConfigurationNamespace);
}
