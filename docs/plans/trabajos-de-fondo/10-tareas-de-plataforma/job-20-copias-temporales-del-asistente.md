# E10 · Job 20 · Copias temporales del Asistente

_Fecha de origen · 2026-12-20_

**Estado:** pendiente · La limpieza y el horario están hechos desde el 26/12/2026. Queda lo del panel, parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión aprobada.** `assistant.snapshot-retention` corre en Hangfire **una vez por hora**, al minuto 07. Sin mensajes por copia ni consultas adicionales de recuperación. Queda que sea [configurable desde Plataforma con simulación de impacto](../../despliegue/10-contrato/plan.md#copias-temporales-del-asistente-y-simulador-de-impacto). Intervalo de 1 a 24 horas enteras, una hora inicial. Permitir apagar con advertencia de acumulación, reactivar y ejecutar manualmente con confirmación. Ningún modo amplía las 24 horas de lectura.

## Cómo limpia

1. **Mira de una vez hasta 50.000 copias vencidas.** Son ids y fechas, con un corte fijo y un cursor por vencimiento. Vencen mezcladas entre organizaciones y cada una necesita su propia transacción: de a 100, casi no se juntaban.
2. **Vacía por organización, hasta 100 en cada transacción,** con Plataforma aparte. Reserva los índices y las operaciones con `FOR UPDATE SKIP LOCKED`, vuelve a comprobar dueño y vencimiento, y vacía los campos de `RemoveContent` sin leer el contenido. Conserva el vínculo que impide repetir o cobrar otra vez el pedido.
3. **Lo ocupado espera la vuelta siguiente** con su índice. Un documento ocupado revierte su lote, que se repite de a una copia: solo esa espera. Las demás organizaciones siguen.
4. **Los cinco minutos se miran entre lotes.** Lo que no entra queda para la hora siguiente y la vuelta se informa como parcial. Una vuelta limpia unas trece veces lo que vence en una hora con diez mil personas y cuarenta consultas por día (`CleanupCapacityTests`, medido el 26/12/2026).

## Queda para el panel

- Medir al desplegar el atraso acumulado de resultados de documentos vencidos y comprobar que las pasadas lo drenan.
- Con JP3, que otra versión no sobrescriba el horario elegido al arrancar o detenerse.
- Mantener la limpieza mientras el módulo esté instalado, aunque esté deshabilitado. Mover el horario cambia solo la demora del borrado físico, nunca la vigencia. Mantener independientes las [conversaciones y los archivos del job 19](job-19-retencion-del-asistente.md).

## Evidencia contra repeticiones

Conservar sin vencimiento automático el vínculo técnico mínimo que impide repetir una operación o un cobro de IA. La limpieza descarta el contenido privado al vencer, sin eliminar la identidad de la operación ni restablecer su clave. El job 8 tampoco la elimina. Respetar las bajas previstas. Cualquier purga futura de esos vínculos exige una política específica aprobada y una prueba de que reutilizar una clave antigua no vuelve a ejecutar ni cobrar.

## Pruebas y criterio de cierre

Probar intervalos de 1, 5 y 24 horas, rechazar 0, 25 y fracciones. Cruzar medianoche y reiniciar sin alterar la cadencia. Con el job desactivado probar la lectura antes y al cumplirse las 24 horas. Pasar a manual y ejecutar con confirmación. Repetir el pedido tras la purga y tras el job 8 sin efectos ni cargos adicionales.

Ampliar `AssistantSnapshotRetentionTests`, `AssistantSnapshotReplayRetentionTests`, `AssistantSnapshotConcurrentDeletionTests` y `ScheduledJobClusterTests`. Probar el instante exacto del vencimiento, copias vigentes, bajas simultáneas, Personal, dos organizaciones, Plataforma, dos réplicas, índices inconsistentes y reversión a una versión compatible. Bloquear un documento y comprobar que otra organización termina, que se informa el fallo y que la siguiente pasada recupera el grupo sin duplicar efectos. Comparar simulación y ejecución al mismo corte. Probar cambios de horario, permisos y conflicto de revisión.

Al cambiar la forma de limpiar, volver a medir con `CleanupCapacityTests`, que siembra copias con tamaño real repartidas entre mil organizaciones y corre el trabajo entero con el rol de la app.
