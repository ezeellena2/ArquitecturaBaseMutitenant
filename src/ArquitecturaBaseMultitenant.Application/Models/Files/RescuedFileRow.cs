namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>Un archivo liberado que el rescate acaba de tomar, con el intento ya contado.</summary>
public sealed record RescuedFileRow(Guid Id, int Attempts);
