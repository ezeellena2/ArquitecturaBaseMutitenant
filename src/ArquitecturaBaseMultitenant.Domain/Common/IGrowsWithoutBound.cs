namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>
/// Marca una entidad cuya tabla crece sin fin con el uso (mensajes, auditoría, respuestas, historial): su cantidad de filas
/// no la acota la organización sino el tiempo. Un listado sobre ella no cuenta todas las filas ni salta las anteriores: usa
/// cursor o un conteo con tope (<c>docs/rules/rendimiento.md</c>, «¿Qué crece con el total y no con lo que cambió?»). Es la
/// lista única que leen los tests de consultas constantes (KAN-726) y de planes con índice (KAN-724).
/// </summary>
public interface IGrowsWithoutBound;
