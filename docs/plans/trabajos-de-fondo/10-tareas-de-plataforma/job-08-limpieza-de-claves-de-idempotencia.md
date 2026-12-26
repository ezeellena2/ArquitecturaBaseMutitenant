# E10 · Job 8 · Limpieza de claves de idempotencia

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

`IdempotencyCleanupJob` corre **una vez al día**, a las 03:10 UTC, desde el 26/12/2026. Queda permitir apagar y reactivar `idempotency.cleanup` desde Plataforma según el [contrato de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). El cambio mantuvo la validez de las claves comunes y la retención de los vínculos durables, por defecto 24 horas y 30 días respectivamente. Antes de apagar, advertir que se acumulan respuestas y registros técnicos y que los vínculos durables pueden seguir reconociendo pedidos antiguos hasta la purga. Permitir guardar la decisión sin plazo.

En JP5 y JP6 probar que apagar solo la limpieza conserva la protección ante reintentos y que la pausa persiste tras un reinicio. Una vez finalizado lo ya aceptado, verificar cero consultas de este job mientras esté apagado. Al reactivar, respetar el próximo horario y medir el atraso.

Antes de pasar a diario, medir el volumen. Cada vuelta da un lote por turno y siempre completa la primera: si las organizaciones con vínculos vencidos gastan solas los cinco minutos, de las claves comunes sale un único lote de 5.000. Si la medición lo muestra, limpiar primero las claves y Plataforma. Con la tarea apagada sin plazo, mostrar en el panel cuántas respuestas y vínculos durables vencidos se acumulan y desde cuándo.
