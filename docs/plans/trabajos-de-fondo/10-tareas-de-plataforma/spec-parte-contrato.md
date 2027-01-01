# Trabajos de Plataforma · Contrato y datos

**Estado:** pendiente · Parte de la [spec](spec.md#contrato), que tiene la tabla de rutas. Vale para las entregas 1 y 2. Las rutas de la 3 están en [casos](spec-parte-casos.md#contrato).

## Ejemplos

**`GET scheduled-jobs`**

```json
{ "observedAtUtc": "2026-12-26T12:40:00Z", "attention": 1, "firstPriority": 40,
  "jobs": [{
    "id": "rate-limit.counter-cleanup", "name": "Limpieza de límites de uso", "purpose": "Borra los contadores que ya no cuentan.",
    "function": { "key": "limits", "name": "Límites de uso" },
    "schedule": { "kind": "daily", "timeOfDay": "03:00:00", "timeZoneId": "UTC" },
    "state": "partial", "needsAttention": true,
    "nextStep": "Nada por ahora. A la próxima vuelve a probar. Si mañana sigue igual, avisale a quien mantiene el servicio.",
    "lastExecutionAtUtc": "2026-12-26T03:00:00Z",
    "lastRun": { "number": 481, "startedAtUtc": "2026-12-26T03:00:00Z", "finishedAtUtc": "2026-12-26T03:00:09Z",
      "outcome": "partial", "reason": "scopesFailed", "failedScopes": 1, "affected": 1000, "limitReached": true, "unit": "contadores",
      "resultText": "Falló en 1 organización. En las demás borró más de 1.000 contadores." },
    "lastCompletedAtUtc": "2026-12-25T03:00:09Z", "failuresLast30Days": 0, "partialLast30Days": 2, "nextRunAtUtc": "2026-12-27T03:00:00Z",
    "editable": false, "notEditableReason": "Todavía no se puede cambiar desde acá." }] }
```

**`GET stuck-work`**

```json
{ "observedAtUtc": "2026-12-26T12:40:00Z", "attention": 3, "firstPriority": 20, "older": 0,
  "functions": [{
    "key": "files", "name": "Archivos", "includes": "Fotos, audios y documentos que ya no se usan",
    "measurement": "Revisamos la cola y los archivos liberados hace más de una hora que siguen guardados.",
    "state": "failed", "needsAttention": true, "noticed": false, "sinceUtc": "2026-12-26T09:30:00Z",
    "items": 2, "unit": "archivos", "organizations": 1, "people": null,
    "meanwhile": "Siguen ocupando lugar. No los ve nadie.",
    "nextStep": "Avisale a quien mantiene el servicio: hay que ver por qué no se borran.",
    "breakdown": [{ "state": "failed", "items": 2, "sinceUtc": "2026-12-26T09:30:00Z" }],
    "jobs": [{ "id": "files.safety-net", "name": "Limpieza de cargas sin confirmar" }] }] }
```

## Los demás campos

| Ruta | Campos |
|---|---|
| `scheduled-jobs/{id}` | Los del listado y `work`: la fila de su función en lo trabado, o `null` si no tiene cola |
| `scheduled-jobs/runs` | `items`, `nextCursor` y `hasMore`, de a 10. Enviá el valor recibido en `nextCursor` como `cursor` para continuar con los mismos filtros. Cada corrida lleva `jobId`, `jobName`, `origin` y los campos de `lastRun` |
| `stuck-work/technical` | `observedAtUtc`, `version`, `startedAtUtc` y `publisherConnected`; `queues`, con `queue`, `enabled` y `listening`; `messages`, con `contract`, `queue`, `functionName`, `state`, `items` y `sinceUtc`; y `older` |

- `state` y `outcome` son los de la tabla de palabras: `completed`, `upToDate`, `requested`, `running`, `retrying`, `partial`, `skipped`, `late`, `failed`, `review` y `noData`. Los textos llegan traducidos del servidor.
- `lastExecutionAtUtc` es la fecha conocida de la última ejecución en la lista y en la ficha. Si la ejecutó otra versión y no dejó una fila, la fecha viene del calendario, `lastRun` queda en `null` y se ve «Sin datos». No se inventa un número de corrida.
- La lista y la ficha separan las fallas (`failuresLast30Days`) de las ejecuciones parciales (`partialLast30Days`). Su `reasonText` explica el estado actual, por ejemplo, el turno que no empezó. La última ejecución y cada fila del historial tienen su propio `reasonText` y un `resultText` con el resultado en palabras del trabajo cuando hay una cantidad que informar.
- `reason` es un código cerrado. `reasonText` trae la explicación traducida. En TR-02, `processingDisabled` indica que el proceso está apagado en esta copia y `keyRingMismatch` que las claves de esta copia no coinciden. En ambos casos `affected` cuenta las cuentas derivadas, incluso cero. Con alguna derivación fallida, `outcome` es `partial`, `reason` es `handOverFailed` y `failedScopes` cuenta las fallidas. Nunca viaja el mensaje de una excepción, un nombre de servidor ni un identificador de organización.
- `firstPriority` permite comparar las primeras filas de las dos listas en Inicio. Lo calcula `WorkStatePolicy` con el mismo criterio de orden de las vistas. El valor menor va primero, en empate se muestra la función y sin pendientes llega `null`.
- El listado incluye `purpose` para buscar por nombre, función y propósito sin consultar una ficha por fila.
- `measurement` explica qué se revisó en la ficha de la función. Lo traduce el área que conoce si además de la cola se revisaron sus datos.
- `noticed` dice si la gente nota que esa función se frene. Lo declara la función y ordena la lista.
- `unit` viene traducida en singular para una unidad y en plural para las demás cantidades.
- `organizations` es `null` cuando el pedido no dice de cuál es. `people`, cuando no se puede contar.
- Cada cantidad que pasa de 1.000 se lee «más de 1.000». `limitReached` se refiere solo a la cantidad principal del objeto (`items`, `affected` u `older`). Para personas, organizaciones y fallas se usan, respectivamente, `peopleLimitReached`, `organizationsLimitReached` y `failedScopesLimitReached`. Con 1.000 exactos el indicador es falso.
- Un horario que no entra en «cada tanto», «cada hora» o «todos los días» llega como `custom`, con su próxima vez.
- **En qué zona se dice la hora.** El horario del código viene en UTC y se dice en la zona de la cuenta de quien mira, sacada de la próxima vez: en otra zona puede cambiar el día. El que se guardó en la 2 se dice en la zona elegida, con su nombre, porque ahí se decidió. La última y la próxima vez, siempre en la de quien mira.

**El trabajo va en la consulta de la dirección,** `/plataforma/trabajos?trabajo=…`: todos los identificadores llevan un punto, y el servidor toma por archivo una dirección que termina así.

**Errores.** 400 `Validation.Failed`. 401 y 403 de siempre. 404 `Platform.ScheduledJob.NotFound`, también para uno de un módulo quitado. En la 2: 409 `General.ConcurrencyConflict` si cambió la versión, 409 `Platform.ScheduledJob.TurnedOff` al correr uno frenado y 422 `Platform.ScheduledJob.NotConfigurable`.

## K2 · Horarios y ejecuciones

**Contrato previsto.** K1 conserva sus cinco lecturas. Esta sección define las tres rutas nuevas de Trabajos. La [matriz de E10](../../despliegue/10-contrato/plan.md#matriz-por-tarea) fija las condiciones de cada alta posterior, sin publicar rutas paralelas. La política se lee desde B8. Solo después del relevo de todas las copias se habilitan las escrituras B9 y B10. Los dobles HTTP no habilitan controles en la aplicación.

| Ruta bajo `/api/platform/scheduled-jobs/{id}` | Permiso de Plataforma | Resultado |
|---|---|---|
| `GET next-runs` | `read` | 200 con `nextRunsUtc`, las tres próximas fechas en orden para un horario automático. No guarda ni reserva una ejecución. |
| `PUT` | `manage` y prueba reciente de segundo factor | 200 con la política efectiva, su nueva versión y la próxima ejecución. No corre el trabajo. |
| `POST runs` | `run` y prueba reciente de segundo factor | 202 con `number` consultable en `GET /api/platform/scheduled-jobs/runs?number=…`. Aceptación y resultado son distintos. |

`manage` y `run` incluyen lectura y son independientes entre sí. Los permisos se publican con su primera ruta. Las dos escrituras son sensibles y se auditan con motivo. Nunca se introduce la prueba de segundo factor en la dirección.

**Ejemplo del trabajo 7.** Para la vista previa del 27/12/2026, enviar `kind=weekly&days=1&days=4&timeOfDay=03%3A00%3A00&timeZoneId=America%2FArgentina%2FBuenos_Aires`. El servidor devuelve `{"nextRunsUtc":["2026-12-28T06:00:00Z","2026-12-31T06:00:00Z","2027-01-04T06:00:00Z"]}`. Los días usan ISO, lunes 1 a domingo 7, sin duplicados. Una semana necesita al menos un día. En `daily` se omiten los días. Hora civil con precisión de minuto y segundos en cero. Ante un salto de hora se usa el primer instante válido y ante una repetición se ejecuta una vez.

Cuerpo del cambio para `rate-limit.counter-cleanup`

```json
{ "mode": "automatic", "schedule": { "kind": "weekly", "days": [1, 4], "timeOfDay": "03:00:00", "timeZoneId": "America/Argentina/Buenos_Aires" },
  "pausedUntilUtc": null, "version": 1, "reason": "Evitar el cierre diario" }
```

El listado y la ficha de K1 suman `policy` para los trabajos habilitados. El cambio devuelve esa misma forma. El horario guardado sigue disponible para reanudar. La versión se obtiene al leer, incluso con el horario de origen.

```json
{ "mode": "automatic", "schedule": { "kind": "weekly", "days": [1, 4], "timeOfDay": "03:00:00", "timeZoneId": "America/Argentina/Buenos_Aires" },
  "allowedModes": ["automatic", "manual", "disabled"], "pausedUntilUtc": null, "version": 2, "nextRunAtUtc": "2026-12-28T06:00:00Z" }
```

- El 7 admite también `manual` y `disabled`, ambos sin próxima fecha. Solo el primero permite correr a pedido mientras no haya programación.
- El 8 (`idempotency.cleanup`) y el 14 (`whatsapp.flow-session-cleanup`) admiten `automatic` o `paused`. Solo al pausar se exige `pausedUntilUtc` futuro. Tope de siete días continuos desde el inicio de la pausa, incluso al editarla. Se informa la primera fecha elegible al volver. No se recuperan turnos omitidos.
- Para ejecutar, enviar `{"version":2,"reason":"Revisar la limpieza pendiente","confirmed":true}` e `Idempotency-Key` con UUID no vacío. Ejemplo de aceptación: `{"number":486}`. La misma intención con la misma clave recupera el número sin una segunda ejecución. Tras perder la respuesta, conservar la clave. Un pedido pendiente vence a los diez minutos. Al iniciar, revalidar permiso, operador, plazo y modo. Una omisión se ve en el historial.
- ProblemDetails de K1 y los errores indicados arriba. El 409 por versión conserva el borrador y obliga a releer. Pausado o desactivado impide correr. Clave ausente o inválida da 400 `Request.IdempotencyKeyRequired` y usarla para otro cuerpo da 422 `Request.IdempotencyKeyReused`. Probar TR-07 y TR-08 con el reloj del servidor. La equivalencia de fechas, la durabilidad y el relevo requieren las pruebas de B8–B10.

## Datos

**Ubicación (H01).** Horario e historial van en la base central, esquema `platform`. `dispatch` está en las dos bases: hoy se lee la única que hay, y cuando haya más se suma por destino.

| Tabla | Columnas | Entrega |
|---|---|---|
| `platform.ScheduledJobRuns` | `Number` (secuencia, clave), `JobId`, `Origin`, `RequestedAtUtc`, `StartedAtUtc`, `FinishedAtUtc`, `Outcome`, `Reason`, `FailedScopes`, `HasPendingWork`, `Affected` y `SecurityEventId` | 1 |
| `platform.ScheduledJobPolicies` | `JobId` (clave), modo, frecuencia, días, hora, zona, fin de la pausa y versión | 2 |

- **Nace con lo que necesita la 2:** cuándo se pidió, sin inicio todavía, y la referencia al evento de Auditoría. «Abierta» es solo la corrida que tiene inicio y no tiene final.
- **Índices:** `(JobId, StartedAtUtc, Number)` para la última y el historial, y uno parcial de lo que necesita atención por fecha.
- **Sin datos personales ni de organizaciones.** Quién cambió o pidió algo queda en el `SecurityEvent`. Sin RLS: es una tabla de Plataforma.
- **Volumen.** Con los horarios del punto 7 son unas 37 corridas por día. Se guardan 90 días. Las viejas se borran al anotar cada final, de a 500, sin otro trabajo por reloj.
- **El calendario** se lee de `hangfire.hash` y `hangfire.job` con la conexión de la lectura, no con la de Hangfire. Así respeta el solo lectura y el límite de tiempo del catálogo de IA. Una prueba lo compara con `GetRecurringJobs()` para notar un cambio al actualizar el paquete.
- **Lo trabado** sale de tres funciones de PostgreSQL: `messaging.read_stuck_work`, para los pedidos, y una para Archivos y otra para Difusiones, cuyas tablas son de cada organización. Las tres cumplen lo mismo: devuelven solo cantidades y fechas, llevan `search_path` fijo, nadie más que la aplicación las corre y fallan si hay una organización activa. La aplicación sigue sin leer `dispatch`. Correos y Avisos del tope se leen directo.
- **Índices en `dispatch`.** Dos parciales cubren los efectos sin terminar y la fecha efectiva de los pedidos sin publicar, incluidos los ilegibles. Otro índice busca la última sustitución posterior por contrato, alcance, identificador del trabajo cuando corresponde y fecha. Un pedido anterior terminado no resuelve uno posterior. Para los publicados sin efecto, la condición depende de dos tablas. `dispatch.unclaimed_events` guarda solo la clave de entrega (origen, clave de efecto y revisión). Al publicar, un trigger la agrega si todavía no hay efecto. La primera toma la quita. Si la toma llega antes de la confirmación, la confirmación comprueba el efecto y deja la clave afuera.
- **Convivencia y reversión.** B1 instala el registro privado y los dos triggers para ambas versiones. B1 también permite que `dispatch.work_id` reconozca las difusiones anteriores. B5 crea el índice de sustituciones sin bloquear las escrituras y carga las claves anteriores una vez, después de soltar los bloqueos de creación. La lectura revalida cada candidato para descartar tomas concurrentes. Al revertir B5 salen las consultas y los tres índices. Al revertir B1 se descarta el registro auxiliar. No cambia ningún evento ni efecto. Al volver a subir se recuperan incluso pedidos que llevan más de 30 días esperando.
- **Dos versiones.** La tabla y las funciones son aditivas. Una copia vieja corre sin anotar y se ve «Sin datos».
- **Sin caché ni cuota propias.** Cuentan las cuotas generales. Las dos vistas leen de PostgreSQL, así que contestan aunque RabbitMQ o Redis estén caídos.
- **Cero consultas periódicas nuevas:** se lee al abrir la pantalla, al entrar a Inicio o al preguntar.
