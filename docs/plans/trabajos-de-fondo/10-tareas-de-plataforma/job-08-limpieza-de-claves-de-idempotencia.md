# E10 · Job 8 · Limpieza de claves de idempotencia

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

Pasar `IdempotencyCleanupJob` de cada hora a **una vez al día** en Hangfire. Permitir apagar y reactivar `idempotency.cleanup` desde Plataforma según el [contrato de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). Mantener la validez de las claves comunes y la retención de los vínculos durables, por defecto 24 horas y 30 días respectivamente. Antes de apagar, advertir que se acumulan respuestas y registros técnicos y que los vínculos durables pueden seguir reconociendo pedidos antiguos hasta la purga. Permitir guardar la decisión sin plazo.

En JP5 y JP6 probar que apagar solo la limpieza conserva la protección ante reintentos y que la pausa persiste tras un reinicio. Una vez finalizado lo ya aceptado, verificar cero consultas de este job mientras esté apagado. Al reactivar, respetar el próximo horario y medir el atraso. Ampliar `IdempotencyCleanupTests` y `DurableIdempotencyTests` para comprobar que se eliminan solo registros vencidos, se omiten filas bloqueadas y se conservan los efectos originales de cada organización y de Plataforma.

Antes de pasar a diario, reutilizar `CleanupDrain` en lugar del tope de 100 lotes de 5.000 y medir el volumen. Con la tarea apagada sin plazo, mostrar en el panel cuántas respuestas y vínculos durables vencidos se acumulan y desde cuándo. Agregar el índice por organización y creación que usa el borrado de vínculos. **Defecto actual:** en `IdempotencyStore.ReserveAsync`, si un `ReleaseAsync` concurrente o un vencimiento borra la fila entre el `INSERT` y el `SELECT`, se lanza una excepción y el pedido termina en 500. Reintentar la reserva una vez o responder el conflicto de idempotencia. Prueba: liberación concurrente durante la reserva sin error 500 ni efecto doble.
