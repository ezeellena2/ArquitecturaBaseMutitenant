using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence;

/// <summary>Los topes y la bandeja son centrales. Pedidos, participantes y adjuntos pertenecen a su organización.</summary>
internal sealed class HelpdeskModelContributor : IPersistenceModelContributor
{
    public string ConfigurationNamespace => typeof(Configurations.HelpdeskRequestConfiguration).Namespace!;
    public IReadOnlyDictionary<Type, string> GlobalEntities { get; } = new Dictionary<Type, string>
    {
        [typeof(HelpdeskChatEntry)] = Schemas.Platform,
        [typeof(HelpdeskTicket)] = Schemas.Platform,
        [typeof(HelpdeskIncident)] = Schemas.Platform,
        [typeof(HelpdeskSettings)] = Schemas.Platform,
    };
    public void Configure(ModelBuilder builder) => builder.ApplyConfigurationsFromAssembly(GetType().Assembly,
        type => type.Namespace == ConfigurationNamespace);
}
