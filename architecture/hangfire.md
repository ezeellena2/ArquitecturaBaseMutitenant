---
title: "Hangfire · Trabajos programados"
sidebarTitle: "Horarios con Hangfire"
icon: "calendar-clock"
description: "Qué tenía que correr a una hora y cómo ver si corrió."
---

**¿Qué tenía que ejecutarse a esa hora?** Hangfire mantiene el calendario de la aplicación. Por ejemplo, borra las invitaciones cerradas hace más de 30 días y limpia documentos descartados. Para seguir la entrega de un mensaje, consultá [RabbitMQ](/architecture/rabbitmq).

Para consultar la última corrida, su resultado y lo que quedó pendiente, empezá por [Trabajos de Plataforma](/features/plataforma-trabajos). Con el número de la corrida podés buscar sus registros en el servidor.

## 1. Del calendario a la ejecución

**Cómo corre un trabajo por reloj:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega la hora, en UTC"] --> B["Una copia intenta tomar el turno"]
  B -->|"La anterior sigue corriendo"| C["Se saltea esta vuelta"]
  B -->|"Turno libre"| D["Corre el trabajo"]
  D -->|"Falla o pierde el turno"| E["Queda como fallido, sin reintento"]
  D -->|"Sale bien"| F["Espera la próxima fecha"]
  C --> F
  E --> F
```

1. Cada trabajo declara un identificador estable y una expresión de calendario en UTC. Buscá ambos en el [inventario de trabajos por reloj](/architecture/trabajos-de-fondo#3-trabajos-por-reloj).
2. Al iniciar o apagar una copia, `ScheduledJobCatalogSync` sincroniza los trabajos registrados. Durante un despliegue conserva los que declara otra copia viva. Una versión que desconoce un identificador lo omite.
3. Cuando llega la hora, una copia intenta tomar el bloqueo de PostgreSQL para ese identificador. Si la anterior todavía trabaja, se saltea esa vuelta. Dos trabajos distintos sí pueden correr a la vez.
4. `ScheduledJobDispatcher` abre un ámbito para ejecutar el trabajo. Si pierde la sesión del bloqueo, cancela la ejecución. Los trabajos que recorren organizaciones usan `TenantJobRunner` para entrar a cada una por separado.

Un horario marca cuándo toca revisar el estado. Por ejemplo, una conversación del Asistente puede haber vencido aunque todavía no haya pasado la limpieza que la borra. Probá por separado que ya no aparezca en la lista.

## 2. Leer el tablero

Entrá a Plataforma con permiso de lectura de auditoría y abrí `/ops/hangfire` en el dominio principal. El tablero es de solo lectura. Los requisitos de acceso y la retención están en la [guía de operación](/despliegue/salud-y-ops#el-tablero-de-hangfire).

| Pregunta | Dónde mirar | Cómo interpretarlo |
|---|---|---|
| ¿Hay una copia atendiendo trabajos? | **Servers** | Compará el último latido con el momento del incidente. |
| ¿Cuándo le tocaba? | **Recurring jobs** | Buscá por identificador, compará UTC con la hora del caso y mirá la última ejecución. |
| ¿Por qué se salteó? | **Deleted** | Para una corrida omitida por superposición, revisá la duración de la anterior. El trabajo recurrente sigue registrado. |
| ¿Qué falló? | **Failed** | Registrá hora, identificador y tipo de error. El despachador desactiva el reintento automático. La próxima fecha inicia otra corrida. |
| ¿Terminó la limpieza? | El log de la aplicación | Una limpieza que gasta su tiempo y deja trabajo para la vuelta siguiente avisa `ran out of time` con su identificador, aunque el tablero la muestre bien. Es normal después de varios días sin correr. Si se repite, no da abasto. |

## 3. Ejemplo de diagnóstico con un adjunto

Si la foto que llegó al chat sigue pendiente, revisá el [turno de descarga en RabbitMQ](/architecture/rabbitmq). La descarga avanza por turnos y cada archivo conserva su próximo intento. El arranque de la API revisa si falta un turno. Hangfire ya no busca descargas pendientes cada cinco minutos.

Si el problema es que un adjunto eliminado sigue ocupando espacio, mirá primero la cola `files`: el borrado se reintenta ahí durante un día. Después buscá `files.safety-net`, que corre a las 04:15 UTC. Ese trabajo revisa el diario del almacén y vuelve a pedir la eliminación de un archivo liberado que nadie está borrando. Una ejecución exitosa puede haber encontrado cero archivos elegibles. Seguí la [limpieza física](/architecture/limpiezas-y-retencion#4-cuándo-desaparece-un-archivo) y la cola `files` para confirmar el resultado.

## 4. Referencias para desarrollo

- [Reglas para programar un trabajo](/rules/trabajos-de-fondo) y [motivo de la separación de los motores](/decisions/0076-mensajeria-y-trabajos-programados).
- En `Infrastructure/Scheduling`, consultá `ScheduledJobCatalogSync`, `SkipWhenRunningAttribute` y `ScheduledJobDispatcher`. El ejemplo está en `Files/StoredFileSafetyNetJob.cs` de esa capa.
