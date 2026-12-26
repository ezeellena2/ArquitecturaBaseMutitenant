# E10 · Job 7 · Limpieza de contadores vencidos

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

`RateLimitCounterCleanupJob` corre **una vez al día**, a las 03:00 UTC, desde el 26/12/2026. Queda incluir `rate-limit.counter-cleanup` en el panel según el [contrato de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). Al desactivarlo, advertir que se acumularán contadores vencidos en PostgreSQL y permitir guardar. Mantener la decisión hasta que el operador la cambie, incluso tras reinicios y relevos. Las cuotas siguen vigentes y cada período nuevo usa su propio contador.

Probar en JP5 y JP6 que, terminada cualquier ejecución ya aceptada, el modo desactivado evita tanto el borrado global como la consulta de organizaciones con vencidos. Al reactivar, respetar el próximo horario sin repetir turnos omitidos. Con `DistributedRateLimitTests` y `WindowQuotaCounterIntegrationTests`, verificar que se purgan solo períodos vencidos, incluso tras una caída de Redis. Medir el atraso tras una pausa. La capacidad de una pasada se mide a mano con `CleanupCapacityTests`.

**Cupo diario de IA (defecto actual).** `AssistantQuotaDayResolver` toma el día de la fecha local, así que cambiar la zona de la organización abre otro día con el cupo entero. Contar también lo gastado y reservado en los otros días que no terminaron, como `IWindowQuotaCounter`, con prueba para la clave propia y la de Plataforma.
