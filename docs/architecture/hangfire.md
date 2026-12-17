# Hangfire · Trabajos programados

**¿Qué tenía que ejecutarse a esa hora?** Hangfire mantiene el calendario de la aplicación. Por ejemplo, revisa invitaciones vencidas y busca descargas que quedaron pendientes. Para seguir una acción concreta después de guardarla, pasá a [Wolverine](wolverine.md).

## 1. Del calendario a la ejecución

1. Cada trabajo declara un identificador estable y una expresión de calendario en UTC. Buscá ambos en el [inventario de trabajos por reloj](trabajos-de-fondo.md#3-trabajos-por-reloj).
2. Al iniciar o apagar una copia, `ScheduledJobCatalogSync` sincroniza los trabajos registrados. Durante un despliegue conserva los que declara otra copia viva. Una versión que desconoce un identificador lo omite.
3. Cuando llega la hora, una copia intenta tomar el bloqueo de PostgreSQL para ese identificador. Si la anterior todavía trabaja, se saltea esa vuelta. Dos trabajos distintos sí pueden correr a la vez.
4. `ScheduledJobDispatcher` abre un ámbito para ejecutar el trabajo. Si pierde la sesión del bloqueo, cancela la ejecución. Los trabajos que recorren organizaciones usan `TenantJobRunner` para entrar a cada una por separado.

Un horario marca cuándo toca revisar el estado. Por ejemplo, una invitación puede haber vencido aunque todavía no haya pasado el proceso que la marca como vencida. Probá el acceso por separado.

## 2. Leer el tablero

Entrá a Plataforma con permiso de lectura de auditoría y abrí `/ops/hangfire` en el dominio principal. El tablero es de solo lectura. Los requisitos de acceso y la retención están en la [guía de operación](../despliegue/salud-y-ops.md#el-tablero-opshangfire).

| Pregunta | Dónde mirar | Cómo interpretarlo |
|---|---|---|
| ¿Hay una copia atendiendo trabajos? | **Servers** | Compará el último latido con el momento del incidente. |
| ¿Cuándo le tocaba? | **Recurring jobs** | Buscá por identificador, compará UTC con la hora del caso y mirá la última ejecución. |
| ¿Por qué se salteó? | **Deleted** | Para una corrida omitida por superposición, revisá la duración de la anterior. El trabajo recurrente sigue registrado. |
| ¿Qué falló? | **Failed** | Registrá hora, identificador y tipo de error. El despachador desactiva el reintento automático. La próxima fecha inicia otra corrida. |

## 3. Ejemplo de diagnóstico con un adjunto

Este ejemplo corresponde al calendario anterior. Con el [corte local](../despliegue/base-de-datos.md#arranque-de-la-cola-de-archivos-en-aspire), el arranque revisa los pendientes y se retira el horario de rescate al salir las copias que todavía lo declaran.

Llega una foto al chat. Normalmente la descarga empieza por un mensaje en cola. Si se pierde el turno, el trabajo `whatsapp.chat-media-rescue` busca archivos pendientes que ya pasaron el margen de espera. Revisa las organizaciones afectadas y Plataforma por separado. Solo pide otro turno cuando falta uno vigente.

Una corrida exitosa puede haber encontrado **cero** archivos para recuperar. Si la foto sigue pendiente, seguí el [turno de descarga en Wolverine](wolverine.md#3-un-turno-de-descarga). El calendario por sí solo no confirma la entrega.

## 4. Referencias para desarrollo

- [Reglas para programar un trabajo](../rules/trabajos-de-fondo.md) y [motivo de la separación de los motores](../decisions/0076-mensajeria-y-trabajos-programados.md).
- En `Infrastructure/Scheduling`, consultá `ScheduledJobCatalogSync`, `SkipWhenRunningAttribute` y `ScheduledJobDispatcher`. El ejemplo está en `Modules/WhatsApp/WhatsAppChatMediaRescueJob.cs` de esa capa.
