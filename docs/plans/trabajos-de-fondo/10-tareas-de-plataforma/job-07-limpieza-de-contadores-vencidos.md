# E10 · Job 7 · Limpieza de contadores vencidos

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

Cambiar el horario base de `RateLimitCounterCleanupJob` de cada hora a **una vez al día** en Hangfire. Incluir `rate-limit.counter-cleanup` en el panel según el [contrato de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). Al desactivarlo, advertir que se acumularán contadores vencidos en PostgreSQL y permitir guardar. Mantener la decisión hasta que el operador la cambie, incluso tras reinicios y relevos. Las cuotas siguen vigentes y cada período nuevo usa su propio contador.

Probar en JP5 y JP6 que, terminada cualquier ejecución ya aceptada, el modo desactivado evita tanto el borrado global como la consulta de organizaciones con vencidos. Al reactivar, respetar el próximo horario sin repetir turnos omitidos. Con `DistributedRateLimitTests` y `WindowQuotaCounterIntegrationTests`, verificar que se purgan solo períodos vencidos, incluso tras una caída de Redis. Pasar a diario sin cambiar los 50 lotes de 1.000 reduce 24 veces la capacidad: reutilizar `CleanupDrain` antes del cambio y medir volumen diario y atraso tras una pausa. Revisar el período de la cuota diaria al cambiar la zona de la organización: hoy un cambio de zona puede abrir un contador nuevo y reiniciar el cupo del día. Prueba en `WindowQuotaCounterIntegrationTests`: cambiar de zona a mitad del día no habilita más pedidos que el cupo.
