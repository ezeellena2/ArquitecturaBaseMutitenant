namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

/// <summary>Códigos de cierre que el canal atribuye al servicio. Consultarlos no requiere instanciar el transporte.</summary>
internal sealed record ChannelServiceFailures(string Channel, string[] Codes);
