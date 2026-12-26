# Trabajos de Plataforma (spec)

**Estado:** pendiente · Un solo desarrollo para los dos paneles, el de trabajos automáticos ([decisión 319](../../formularios/hoja-de-ruta.md#decisiones-del-traspaso-22)) y el de colas. Contrastada con `main` `34a43b6ec` el 26/12/2026. Los pasos están en el [plan](plan.md).

Sigue en tres partes:
- [catálogo](spec-parte-catalogo.md): el nombre y el para qué de cada trabajo y cada función;
- [canales](spec-parte-canales.md): qué se puede pedir por cada uno, con quién, y las preguntas con que se cierra;
- [casos de una organización](spec-parte-casos.md): las entregas 3 y 4.

## En una mirada

Un operador entra a **Administración → Trabajos** y encuentra dos vistas.

| Vista | Qué contesta |
|---|---|
| **Horarios** | Qué corre solo, cuándo corrió, cómo terminó y cuándo vuelve a correr |
| **Qué está trabado** | Qué se frenó, desde cuándo, y si se arregla solo o hay que hacer algo |

| Entrega | Qué se puede hacer | Espera |
|---|---|---|
| **1 · Ver** | Las dos vistas y las mismas preguntas en el Asistente de Plataforma. No cambia nada | K1, Carpetas y el punto 7 en `main` |
| **2 · Cambiar** | Cambiar el horario, apagar y correr ahora los trabajos 7, 8 y 14. Los demás se suman de a uno | La 1 |
| **3 · Casos de una organización** | Elegir una organización con un motivo y ver qué tiene trabado | La 1 y el trabajo 12 en `main` |
| **4 · Intervenir** | Tomar un caso, conciliar un resultado dudoso y recuperar un archivo | La 3 |

La 2 y la 3 pueden ir a la par: tocan archivos distintos.

## Qué leer

1. **Lo que ya existe:** [Hangfire](../../../architecture/hangfire.md), [RabbitMQ](../../../architecture/rabbitmq.md) y el [inventario de trabajos](../../../architecture/trabajos-de-fondo.md).
2. **Decisiones:** [0042](../../../decisions/0042-operadores-de-plataforma.md) (operadores), [0060](../../../decisions/0060-dos-versiones-conviven.md) (dos versiones), [0061](../../../decisions/0061-nadie-da-lo-que-no-tiene.md) (nadie da lo que no tiene), [0068](../../../decisions/0068-acciones-del-asistente.md) y [0074](../../../decisions/0074-ia-integral-reportes-y-mcp.md) (IA), [0076](../../../decisions/0076-mensajeria-y-trabajos-programados.md) y [0083](../../../decisions/0083-transporte-rabbitmq.md) (trabajos y mensajes).
3. **Fichas:** [trabajos de fondo](../../../rules/trabajos-de-fondo.md), [permisos](../../../rules/permisos.md), [persistencia](../../../rules/persistencia-ef.md), [fechas](../../../rules/fechas-y-zonas.md), [rendimiento](../../../rules/rendimiento.md) y [textos](../../../rules/textos-y-traducciones.md). En la 2, además, [concurrencia](../../../rules/concurrencia.md) e [idempotencia](../../../rules/idempotencia.md).
4. **Código para copiar:** `PlatformAuditController` y `PlatformAuditService`, `PlatformSecurityReadSource`, la migración `PlatformOperatorIntegrationPermissions` y, en el front, `SecurityAuditPage.tsx`.
5. **Cómo declara un área lo suyo para la IA:** `ia-base-comun/spec-parte-declaracion.md`, del chat Base de IA. Acá no se define aparte.
6. **Referencia de producto:** `ScheduledJobsSettingsService` de ArquitecturaBase guarda por revisión, avisa el cambio y ejecuta aparte. No guarda cómo terminó cada corrida.

## Qué se construye

### Un solo lugar

Una entrada en el menú, **Administración → Trabajos**, y adentro el selector de dos vistas que ya usa la app en Chats («Clientes | Internos»). Las pantallas de Horarios son las 13 parejas JP1 aprobadas: cambia dónde están, no cómo son. El tablero técnico `/ops/hangfire` queda igual, de lectura.

### Permisos

| Permiso | Qué deja hacer | Nace en | Segundo factor |
|---|---|---|---|
| `platform.jobs.read` | Ver las dos vistas, el historial y el detalle técnico | 1 | No |
| `platform.jobs.manage` | Cambiar el horario, apagar y prender. Incluye ver | 2 | Sí |
| `platform.jobs.run` | Correr ahora. Incluye ver | 2 | Sí |
| `platform.jobs.inspect` | Entrar al caso de una organización, con motivo. Incluye ver | 3 | No, pero deja su evento |

**Uno solo para ver.** Un trabajo y su cola son la misma pregunta: con dos permisos, alguien vería la mitad. Ninguna de las dos vistas muestra organizaciones, personas ni contenido.

**Quién lo recibe el primer día.** Ver, quien hoy ve Auditoría, que ya abre el tablero técnico, y quien administra operadores. Los otros tres, solo quien administra operadores, que después los reparte. Cada permiso nace con su primera ruta, nunca antes.

### Las mismas palabras

Una sola lista para las dos vistas, el Asistente y el manual. Ninguna otra palabra nombra un estado.

| Palabra | Qué quiere decir | En un trabajo | En una cola | ¿Se arregla solo? |
|---|---|---|---|---|
| **Completada** | Terminó y no quedó nada afuera | sin fallas ni restos | — | — |
| **Al día** | No hay nada esperando de más | — | nada pendiente fuera de plazo | — |
| **En curso** | Está corriendo ahora | tiene su bloqueo tomado | — | — |
| **Reintentando** | Falló y el sistema vuelve a probar | — | espera su próximo intento | Sí |
| **Parcial** | Una parte falló o no entró en el tiempo | falló una organización o se agotó el tiempo | — | Sí, la próxima vez |
| **Omitida** | No hacía falta o no podía | la anterior seguía, o esta instalación no lo usa | — | Sí |
| **Demorada** | Tendría que haber pasado y no pasó | no corrió a su hora | no salió, nadie la tomó o se cortó | A veces |
| **Falló** | Terminó con error o se acabaron los intentos | la corrida entera | sin más intentos | No |
| **A revisar** | No se sabe si llegó a hacerse, o se rechazó | — | resultado dudoso o contrato inválido | No |
| **Sin datos** | No hay registro. No quiere decir que esté bien | corrió antes de guardar historial | — | — |

**Requieren atención** A revisar, Falló, Demorada, Parcial y lo que lleva más de una hora Reintentando. En las dos vistas van primero, en ese orden, y el resto por nombre.

### Cómo se cruza un trabajo con su cola

Por la **función**: lo que una persona reconoce, como «Archivos» o «Plantillas de WhatsApp». Cada trabajo y cada mensaje declaran la suya en su propio código, y una prueba exige que ninguno quede sin función ni textos. El [catálogo](spec-parte-catalogo.md#funciones) tiene las 17.

- En la ficha de un trabajo se ve cómo está la cola de su función, con el enlace.
- En una función trabada se ve qué trabajo la ayuda y cuándo vuelve a correr.
- Una función sin horario dice «Se hace apenas hace falta». Así se explica por qué el 13 y el 18 ya no están en Horarios.

**La lista sale de lo instalado.** El panel lee el catálogo de la copia que contesta y nunca una cantidad fija. Un trabajo que sale del calendario desaparece solo de Horarios y su función sigue en la otra vista.

### Con qué se contesta «terminó bien»

**Hoy no se puede contestar.** Hangfire dice `Succeeded` cuando el trabajo no lanzó un error, y casi todos anotan en el log la falla de una organización y siguen (`TenantJobRunner.RunEachAsync`). Ninguno informa que quedó a medias. También figura `Succeeded` lo que no hizo nada, por ejemplo con WhatsApp apagado. Y Hangfire borra las corridas exitosas al día.

**Cada trabajo dice cómo terminó, y se guarda.** `IScheduledJob.RunAsync` pasa a devolver un resultado: cuántas organizaciones o partes fallaron, si quedó trabajo sin hacer, cuánto se procesó y, si no corrió, por qué. Sin devolverlo no compila, así que un trabajo nuevo no puede callarse. Solo es **Completada** si nada falló y nada quedó pendiente.

- El despachador anota el comienzo y el final. Si no puede anotar, el trabajo corre igual: la limpieza importa más que el registro.
- Si la copia se apaga a la mitad, la corrida queda abierta. Se ve «En curso» mientras PostgreSQL tenga tomado su bloqueo, y «Falló, se cortó» cuando ya no.
- Una corrida con alguna falla también queda en rojo en `/ops/hangfire`, para que los dos tableros digan lo mismo.
- Se guarda **cuántas** organizaciones fallaron, nunca cuáles. Cuáles se ve en la entrega 3, con motivo.
- Lo que corrió antes, o en una copia de la versión anterior, dice «Sin datos» con su fecha.

### Qué está trabado

Una fila por cada función que tiene cola: qué estado tiene, cuántos pedidos, desde cuándo y qué conviene hacer. La función toma el estado más grave de lo que tiene, en este orden: A revisar, Falló, Demorada, Reintentando y Al día. Las que solo tienen horario se ven en Horarios. «Con problemas» es lo que se ve al entrar. «Todas» muestra también las que están al día.

- **Se mira lo pedido en los últimos 30 días.** Lo más viejo se cuenta aparte en el detalle técnico: sin esto, una falla de hace meses taparía lo de hoy.
- **Una señal vieja no cuenta** si otra posterior de lo mismo ya terminó bien. Una entrega reemplazada por su revisión siguiente, tampoco.
- **Tres funciones leen además su dato propio,** porque una cola vacía puede tapar un problema. Archivos cuenta los liberados que siguen ocupando lugar. Difusiones, las que quedaron en pausa. Avisos del tope de IA, los que nadie recibió: con eso se cierra lo que dejó abierto el trabajo 18. Son las tres que aprobó Ezequiel el 20/12.
- **Lo que no se mide se dice.** No sabemos cuántos mensajes tiene RabbitMQ en cada cola ni si otra copia está escuchando. Sí sabemos lo que no salió, lo que nadie tomó y lo que falló. El detalle técnico suma las escuchas de la copia que contesta, con ese nombre.

### Cambiar un horario (entrega 2)

Vale lo aprobado para la 319: guardar no ejecuta, y correr ahora es otra acción con otro permiso.

- **Qué se puede.** Los trabajos 7, 8 y 14: todos los días o algunos, a una hora y en una zona; correr solo a pedido; o apagados sin fecha. Los controles de los demás están en la [matriz por tarea](../../despliegue/10-contrato/plan.md#matriz-por-tarea) y se habilitan de a uno.
- **Manda lo guardado, no el código.** Hoy cada copia repone el horario del código al arrancar y al apagarse (`ScheduledJobCatalogSync`). Por eso primero se publica una versión que **lee** el horario guardado, y en la siguiente se permite **escribirlo**. Además, antes de correr, el despachador comprueba que le toca según lo guardado: si una copia vieja repuso el horario viejo, esa vuelta queda Omitida y el horario se corrige.
- **Antes de guardar** se ven las tres próximas veces, calculadas con la misma función que después programa. Una hora que se repite corre una vez. Una que no existe corre en la primera hora válida que sigue.
- **Correr ahora** pide motivo y confirmación. Si ya estaba corriendo, el pedido queda unido a esa corrida. Apagado, se rechaza.
- **Todo queda en Auditoría:** quién, cuándo, qué había, qué quedó y por qué.

## Pantallas

| Tablero | Estado | Qué muestra |
|---|---|---|
| `JP1-Tareas`, `JP1-Historial` y otras 11 parejas | Aprobadas el 23/12 en Genérico | Horarios. En la entrega 1 se usan el estado «Solo consulta» y el historial. El resto, en la 2 |
| `ARQ-Resumen` | A aprobar | Qué está trabado, para todo el servicio (1) |
| `ARQ-Diagnostico` | A aprobar | Detalle técnico (1) |
| `ARQ-Horarios` | A aprobar | Horarios en su lugar nuevo, con el resultado de la última vez a la vista (1) |
| `ARQ-Colas`, `ARQ-Operacion`, `ARQ-Salidas` | A aprobar | Una organización, un caso y los envíos de una difusión (3) |
| `ARQ-Revisar`, `ARQ-Confirmar` | Dibujados, para después | Intervenir (4) |

Cada uno tiene su par `M-` de teléfono, en `docs/design/estudio/ARQ-Trabajos` del front. Los recorridos son `arq-escritorio` y `arq-telefono`.

**Dos cambios sobre JP1,** que se ven en `ARQ-Horarios`: el lugar en el menú y una columna con el resultado de la última ejecución. Sin ella hay que abrir la ficha de cada trabajo para saber cómo terminó. En la 2 vuelve además la columna del modo (automática, a pedido o apagada), que en la 1 sería igual en todas las filas.

**Estados que se dibujan:** con problemas, todo al día, cargando, error con reintento, sin permiso, sin coincidencias, sin datos todavía y textos largos. El estado se lee sin depender del color.

**El Asistente** contesta en el hilo de siempre, con el enlace a la vista. No lleva tablero propio.

## Contrato

Contrato propio de este desarrollo: no espera el K1 de almacenamiento, que no agrega rutas, permisos ni tablas. Todas las rutas son `[Access(Platform)]` con `[HasPlatformPermission]`.

| Ruta | Permiso | Devuelve | Entrega |
|---|---|---|---|
| `GET /api/platform/scheduled-jobs` | read | Todos los trabajos instalados: es un catálogo cerrado y va entero | 1 |
| `GET /api/platform/scheduled-jobs/{id}` | read | Uno, con su para qué, por qué no se puede tocar y su cola | 1 |
| `GET /api/platform/scheduled-jobs/runs` | read | Historial por cursor. Filtros `jobId`, `number` y `attention` | 1 |
| `GET /api/platform/stuck-work` | read | Una fila por función | 1 |
| `GET /api/platform/stuck-work/technical` | read | Por cola y contrato, lo de más de 30 días y las escuchas de esta copia | 1 |
| `GET /api/platform/scheduled-jobs/{id}/next-runs` | read | Las tres próximas veces de un horario sin guardar | 2 |
| `PUT /api/platform/scheduled-jobs/{id}` | manage | El horario guardado, su versión y la próxima vez | 2 |
| `POST /api/platform/scheduled-jobs/{id}/runs` | run | 202 con el número de la corrida. `[Idempotent]` | 2 |

```json
{ "observedAtUtc": "2026-12-26T12:40:00Z",
  "jobs": [{
    "id": "rate-limit.counter-cleanup", "name": "Contadores de cuotas",
    "function": { "key": "limits", "name": "Cuotas y pedidos repetidos" },
    "schedule": { "kind": "daily", "timeOfDay": "03:35", "timeZoneId": "UTC" },
    "state": "partial", "needsAttention": true,
    "lastRun": { "number": 481, "startedAtUtc": "2026-12-26T03:35:00Z", "finishedAtUtc": "2026-12-26T03:35:09Z",
      "outcome": "partial", "reason": "scopesFailed", "failedScopes": 1, "affected": 1240 },
    "nextRunAtUtc": "2026-12-27T03:35:00Z", "failuresLast30Days": 2,
    "editable": false, "notEditableReason": "Todavía no se puede cambiar desde acá." }] }
```

```json
{ "observedAtUtc": "2026-12-26T12:40:00Z",
  "functions": [{
    "key": "files", "name": "Archivos", "state": "review", "needsAttention": true,
    "items": 2, "unit": "archivos", "oldestSinceUtc": "2026-12-26T09:30:00Z", "selfHeals": false,
    "nextStep": "Hay que revisar por qué el almacén no los borra.",
    "breakdown": [{ "state": "review", "items": 1, "oldestSinceUtc": "2026-12-26T09:30:00Z" },
                  { "state": "failed", "items": 1, "oldestSinceUtc": "2026-12-26T09:30:00Z" }],
    "jobs": [{ "id": "files.safety-net", "name": "Cargas sin confirmar", "nextRunAtUtc": "2026-12-27T03:20:00Z" }] }] }
```

- `state` y `outcome` son los de la tabla de palabras: `completed`, `upToDate`, `running`, `retrying`, `partial`, `skipped`, `late`, `failed`, `review` y `noData`. Los textos llegan traducidos del servidor.
- `reason` es un código cerrado. Nunca viaja el mensaje de una excepción, un nombre de servidor ni un identificador de organización.
- Las cantidades tienen tope: pasado 1.000 llegan con `hasMore` y se leen «más de 1.000».
- Un horario que no entra en «cada tanto», «cada hora» o «todos los días» llega como `custom`, con su próxima vez.

**Errores.** 400 `Validation.Failed`. 401 y 403 de siempre. 404 `Platform.ScheduledJob.NotFound`, también para uno de un módulo quitado. En la 2: 409 `General.ConcurrencyConflict` si cambió la versión, 409 `Platform.ScheduledJob.TurnedOff` al correr uno apagado y 422 `Platform.ScheduledJob.NotConfigurable`. Si falla una consulta, falla la vista entera: nunca se muestra «al día» porque una fuente no contestó.

**Se actualiza al abrir o con «Actualizar».** Sin refresco automático.

## Datos

**Ubicación (H01).** Horario e historial van en la base central, esquema `platform`. `dispatch` está en las dos bases: hoy se lee la única que hay, y cuando haya más se suma por destino.

| Tabla | Columnas | Entrega |
|---|---|---|
| `platform.ScheduledJobRuns` | `Number` (secuencia, clave), `JobId`, `Origin`, `StartedAtUtc`, `FinishedAtUtc`, `Outcome`, `Reason`, `FailedScopes`, `HasPendingWork`, `Affected` | 1 |
| `platform.ScheduledJobPolicies` | `JobId` (clave), modo, frecuencia, días, hora, zona y versión | 2 |

- **Índices:** `(JobId, StartedAtUtc, Number)` para la última y el historial, y uno parcial de lo que necesita atención por fecha.
- **Sin datos personales ni de organizaciones.** Quién cambió o pidió algo queda en el `SecurityEvent`, y la corrida guarda solo su referencia. Sin RLS: es una tabla de Plataforma.
- **Volumen.** Con los horarios del punto 7 son unas 37 corridas por día. Se guardan 90 días. Las viejas se borran al anotar cada final, de a 500, sin otro trabajo por reloj.
- **La próxima vez** se lee de `hangfire.hash` con la conexión de la lectura, no con la de Hangfire. Así respeta el solo lectura y el límite de tiempo del catálogo de IA. Una prueba la compara con `GetRecurringJobs()` para notar un cambio al actualizar el paquete.
- **Qué está trabado** sale de `messaging.read_stuck_work`, una función de PostgreSQL que devuelve cantidades y fechas por contrato y estado. La aplicación no tiene acceso a `dispatch` y sigue sin tenerlo. La función no devuelve ids, organizaciones ni cuerpos.
- **Índices en `dispatch`:** uno parcial para los efectos sin terminar y otro para lo rechazado. Lo publicado que nadie tomó se busca en las últimas 24 horas. El índice se elige midiendo con 100.000 mensajes.
- **Dos versiones.** La tabla y la función son aditivas. Una copia vieja corre sin anotar y se ve «Sin datos».
- **Cero consultas periódicas nuevas:** se lee al abrir la pantalla o al preguntar.

## Pasos

Los pasos, con sus archivos, la pieza que copian y su prueba, están en el [plan](plan.md#entrega-1--ver). El orden es contrato, y después back y front a la par.

## Aceptación de contrato

### TR-01 · Terminó a medias

**Cambio.** Agregado

**Prueba.** Tres organizaciones con contadores vencidos y una que falla. Correr el trabajo.

**Resultado exigido.** Las otras dos quedan limpias. La corrida dice Parcial, con una falla, en la pantalla, en el Asistente y en rojo en `/ops/hangfire`. No se ve qué organización fue.

### TR-02 · No hizo nada

**Cambio.** Agregado

**Prueba.** Correr la revisión de plantillas con WhatsApp apagado. Correr otro mientras el anterior sigue.

**Resultado exigido.** Las dos quedan Omitidas, cada una con su motivo. Ninguna figura Completada.

### TR-03 · Se cortó a la mitad

**Cambio.** Agregado

**Prueba.** Con dos copias, matar la que está corriendo. Consultar antes y después de la corrida siguiente.

**Resultado exigido.** Pasa de «En curso» a «Falló, se cortó» sin esperar a la próxima vez. La siguiente queda aparte.

### TR-04 · Nadie de afuera

**Cambio.** Agregado

**Prueba.** Pedir cada ruta y cada lectura como persona, como dueño de una organización, con una credencial MCP y como operador sin el permiso. Quitar el permiso con la pantalla abierta y entre que el Asistente consulta y contesta.

**Resultado exigido.** 403 en las rutas. La herramienta no aparece ni se puede invocar directo. Después de quitarlo, no se entrega el resultado.

### TR-05 · Trabado de verdad

**Cambio.** Agregado

**Prueba.** Apagar el publicador, apagar una escucha, agotar los intentos, vencer una reserva, rechazar un contrato y dejar un diferido para mañana. Después, resolver una señal vieja con otra nueva.

**Resultado exigido.** Demorada, Demorada, Falló, Demorada, A revisar y nada por el diferido. La señal resuelta deja de contar. Con cada caso solo cambia su función.

### TR-06 · Lo instalado manda

**Cambio.** Agregado

**Prueba.** Agregar un trabajo y un mensaje de prueba. Quitar un módulo. Convivir con una copia que no los conoce.

**Resultado exigido.** Aparecen y desaparecen sin tocar la pantalla. Sin función o sin textos, no compila o falla la prueba de arquitectura. Lo que esta copia no conoce se cuenta en «Otros».

### TR-07 · El horario guardado sobrevive

**Cambio.** Modificado

**Prueba.** Guardar «domingos a las 4» y después arrancar y apagar una copia con el horario viejo, en los dos órdenes. Repetir con el trabajo apagado.

**Resultado exigido.** Corre solo el domingo a las 4, o nunca si está apagado. Lo que disparó la copia vieja queda Omitido y el horario se corrige.

### TR-08 · Un solo efecto

**Cambio.** Agregado

**Prueba.** Doble clic en «Correr ahora», respuesta perdida, pedido que coincide con la hora y dos operadores que cambian el mismo horario.

**Resultado exigido.** Una sola corrida y un número que se puede consultar. El segundo operador recibe un 409 y no pierde lo que escribió.

## Qué verificar al arrancar

| Marca | Qué hay que confirmar | Qué asume esta spec |
|---|---|---|
| Punto 7 | Qué trabajos quedaron, con qué horario y cuáles se partieron | Quedan 14 por reloj. Salieron el 2, el 4, el 11 y el 12 |
| Archivos | Si un borrado que agota sus intentos queda en `failed` | El trabajo 9 ya no los rescata cada hora |
| Base de IA | Que `Exposure`, `Routes`, `Screen` y `Texts` estén en `main` | Si no están, la pantalla sale igual y las lecturas se registran después |
| Carpetas | El menú y el marco del front | Se suma una sola entrada |

## Decisiones tomadas

**De Ezequiel.** La 319: solo lo declarado configurable, guardar y ejecutar son cosas distintas y el tablero técnico queda en lectura. El 20/12: ver Difusiones, Presupuesto de IA y Archivos; un resumen global y el detalle de una organización por vez; revisar, conciliar y recuperar archivos después; pausar una cola, sin decidir. El 23/12: las 13 parejas JP1. El 26/12: no espera la etapa 10, y funciona también desde el Asistente, WhatsApp y MCP. **Eso reemplaza la prohibición de Asistente y MCP que tenían los dos planes, solo para el operador.** Para una organización sigue prohibido.

**Nuestras, técnicas.** Un solo permiso para ver. La lista única de palabras. El cruce por función. Que cada trabajo devuelva cómo terminó y se guarde desde la primera entrega. No medir RabbitMQ por dentro.

**Por confirmar con Ezequiel.** Los tableros `ARQ` de consulta y Trabajos en un solo lugar. Los operadores por WhatsApp y por MCP. Que un cambio pedido por chat abra la pantalla completa. Está escrito con lo recomendado.

## Fuera de esta etapa

- Reconocer a un operador por WhatsApp o MCP: es una pieza común a todo Plataforma.
- Avisarle a alguien cuando algo falla: es del Centro de avisos.
- Los plazos de conservación y sus simuladores: siguen en Configuración, con su permiso.
- Las bandejas de los trabajos 15 y 16: son de WhatsApp. Acá se ve solo cuántos hay a revisar.
- Pausar una cola, ver el contenido de un mensaje, reenviar en masa y administrar RabbitMQ.
- La prueba en destino, que va con la etapa 10.

## Cómo se cierra

Cada entrega cierra sola: sus casos TR, las diez preguntas, la [ficha](plan.md#documentos-de-cada-entrega) `docs/features/plataforma-trabajos.md` con esta matriz, el manual de Plataforma con «Para probar» y la galería contra los tableros en las cuatro marcas. La medición va con 100.000 mensajes y dos copias: hasta tres consultas por vista y cero consultas con la pantalla cerrada o quieta.

## Requisitos previos

K1, Carpetas y el punto 7 en `main`. Base de IA, para registrar las lecturas. La aprobación de los tableros frena solo el front de su vista.
