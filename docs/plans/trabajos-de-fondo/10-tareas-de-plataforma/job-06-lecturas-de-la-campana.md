# E10 · Job 6 · Lecturas de la campana

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

Pasar `notifications.read-cleanup` de cada hora a **una vez al día** en Hangfire. Mantener la ejecución protegida y la exclusión entre réplicas. La [campana actual](../../../features/notificaciones.md) ya guarda qué aviso abrió cada cuenta. Limpiar solo las marcas de más de 90 días desde la lectura. El hecho de origen queda intacto. Si sigue visible, el aviso puede volver a figurar como pendiente de lectura.

Verificar el calendario en `BackgroundCatalogTests` y la retención por cuenta en `NotificationsTests`. Pasar a diario con el tope actual de 20 lotes de 1.000 reduce 24 veces la capacidad. Antes del cambio, reutilizar `CleanupDrain` con presupuesto de tiempo, desempatar por `ReadAtUtc` e ID y registrar lo borrado. Prueba: 25.000 marcas vencidas se borran en una sola corrida diaria. Medir el volumen diario real y la recuperación de una ejecución omitida. Entre cinco y seis de las nueve fuentes tienen ID estable y pueden volver a mostrarse como no leídas a los 90 días; documentarlo en la ficha. Con capacidad suficiente, una marca que cumple el plazo justo después de la limpieza espera hasta el día siguiente.
