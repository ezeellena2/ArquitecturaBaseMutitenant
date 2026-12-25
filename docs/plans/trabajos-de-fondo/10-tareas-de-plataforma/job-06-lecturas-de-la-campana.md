# E10 · Job 6 · Lecturas de la campana

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

Pasar `notifications.read-cleanup` de cada hora a **una vez al día** en Hangfire. Mantener la ejecución protegida y la exclusión entre réplicas. La [campana actual](../../../features/notificaciones.md) ya guarda qué aviso abrió cada cuenta. El hecho de origen queda intacto.

Verificar el calendario en `BackgroundCatalogTests`. Medir el volumen diario real y la recuperación de una ejecución omitida. Con capacidad suficiente, una marca que cumple el plazo justo después de la limpieza espera hasta el día siguiente.
