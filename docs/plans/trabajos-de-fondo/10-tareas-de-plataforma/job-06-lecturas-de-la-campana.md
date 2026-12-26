# E10 · Job 6 · Lecturas de la campana

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

`notifications.read-cleanup` corre **una vez al día**, a las 03:25 UTC, desde el 26/12/2026. La ejecución sigue protegida y con exclusión entre réplicas. La [campana actual](../../../features/notificaciones.md) ya guarda qué aviso abrió cada cuenta. El hecho de origen queda intacto.

Una marca que cumple el plazo justo después de la limpieza espera hasta el día siguiente. La capacidad de una pasada se mide a mano con `CleanupCapacityTests` y la ejecución omitida la prueba `ScheduledJobClusterTests`. Queda mostrarla en el panel, solo de lectura.
