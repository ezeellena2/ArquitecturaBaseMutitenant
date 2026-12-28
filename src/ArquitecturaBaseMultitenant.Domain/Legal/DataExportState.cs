namespace ArquitecturaBaseMultitenant.Domain.Legal;

/// <summary>Estado del pedido. El vencimiento se calcula por fecha aunque el archivo aún exista.</summary>
public enum DataExportState { Queued, Processing, Ready, Failed, Revoked }
