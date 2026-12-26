# E10 · Job 9 · Archivos

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Hecho el 26/12/2026.** El borrado de un archivo liberado ya no depende de `files.safety-net`:

- **Se reintenta solo durante un día** por RabbitMQ, con el mismo aviso y una hora de espera como mucho. Cada archivo del lote tiene su propio plazo.
- **Lo que nadie está haciendo se vuelve a pedir** al arrancar una copia, una hora después, al volver RabbitMQ y en la pasada diaria: lo que falló un día entero, quedó en revisión, reservó una copia que no volvió o se perdió con la cola. Así se recupera también lo que deja la versión anterior, que se rinde a los minutos.
- **La pasada corre una vez por día**, a las 04:15 UTC, después de las limpiezas que liberan archivos. Revisa el diario de cargas sin confirmar de más de 24 horas: confirma las referenciadas y borra las huérfanas.

Lo prueban `FileRescueTests` (caída del almacén y arranque sin la pasada diaria, dos organizaciones, dos copias, reentrega tardía, relevo y pérdida de la cola), `StoredFileLifecycleTests` y, la reversión, `StoredFileCleanupMigrationTests`.

**Por qué la pasada conserva el rescate.** El plan pedía retirarlo. Es una consulta por día y cubre lo que agotó sus intentos sin que haya un arranque en el medio. Los borrados siguen andando con la tarea apagada.

## Pendiente

1. **Panel.** Elegir el horario, apagar y reactivar `files.safety-net` según el [contrato de tareas](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). Al apagarla, advertir que pueden quedar archivos ocupando espacio.
2. **Adjuntos del Asistente.** Pasan a esta pieza con la [migración del job 19](job-19-retencion-del-asistente.md): acceso Personal, su diario y las bajas con archivos pendientes.
3. **Retiro de columnas.** `CleanupAttempts` y `CleanupDueAtUtc` siguen contando los rescates.
