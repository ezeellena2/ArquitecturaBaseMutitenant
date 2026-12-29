namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>La ruta pertenece al catálogo de la instalación aunque esta copia no consuma los turnos.</summary>
public sealed partial class MessagingSchemaDriftTests
{
    static partial void ContributeHelpdeskQueues(List<string> queues) => queues.Add("helpdesk");
}
