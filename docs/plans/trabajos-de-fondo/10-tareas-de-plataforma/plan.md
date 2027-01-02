# Trabajos de Plataforma · Plan

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2026-12-18 · rehecho el 2026-12-26_

**Estado:** en curso · Un solo desarrollo para los dos paneles, el de trabajos automáticos (decisión 319) y el de colas. Es un desarrollo común: no espera la etapa 10. La entrega 1 está en `main`. El 02/01/2027 quedó el código de la 2, la 3 y la 4 en una sola rama. Faltan el reporte `job_runs` de B11, los demás trabajos de B12 y las comprobaciones de S2 y S3. [Hoja de ruta](../../plan-de-desarrollo.md).

**Quién:** lo programa Codex, esta entrega y las que siguen. Lo revisa quien escribió el plan, contra la especificación y la [condición de cierre](../../../guides/condicion-de-cierre.md).

**Spec:** [principal](spec.md) · [catálogo](spec-parte-catalogo.md) · [canales y preguntas](spec-parte-canales.md) · [contrato y datos](spec-parte-contrato.md) · [casos de una organización](spec-parte-casos.md) · [cómo se cierra](spec-parte-cierre.md).

**De dónde viene:** [Traspaso 22, decisión 319](../../traspasos/22/spec.md) · [Matriz por tarea](../../despliegue/10-contrato/plan.md#matriz-por-tarea) · [Calendario](../10-mensajeria/plan.md).

## Forma de trabajo

Contrato primero y después back y front a la par, con respuestas de prueba. Cada entrega entra sola a `main` y sirve sin la que sigue. La 1 la lleva un solo dueño, de punta a punta. La 2 y la 3 pueden ir a la par, porque tocan archivos distintos.

**En todas las tareas:**
- cada clase nueva, y cada archivo del front con lógica, dice arriba, en una o dos líneas, para qué existe y por qué;
- cada carpeta nueva lleva `AGENTS.md`, `CLAUDE.md` y su fila en `docs/architecture/arbol.md`;
- cada tabla nueva lleva su `GRANT` a `mt_app` y deja en verde `RuntimeRoleTableGrantsTests` y `DataClassificationTests`; cada método público de un servicio nuevo, `OperationLog`. Ninguna línea base sube;
- cada pantalla se prueba con axe y con teclado;
- **la entrega se cierra contra las reglas del proyecto, fila por fila.** La recorre quien la hizo y después un agente que no la hizo. Lo que no se cumple no se cierra. Qué tarea cumple cada fila está en [cómo se cierra](spec-parte-cierre.md).

| Paso | Espera | Salida comprobable | Tareas |
|---|---|---|---|
| JP0 · Inventario | T22 y J3 | Hecho para los 20 trabajos. Al arrancar se vuelve a contrastar con lo que dejó el punto 7 | — |
| JP1 · Producto | JP0 | Hechas las decisiones, las 13 parejas ([cotejo](jp1-cotejo-de-tableros.md)) y las siete `ARQ` de consulta | — |
| JP2 · Contrato | JP1 | Rutas, permisos, textos, ejemplos y dobles. Es propio: no usa nada del contrato de almacenamiento. Toca los mismos archivos que él y que Carpetas, y los dos ya están en `main` | K1, K2, K3 |
| JP3 · Horario guardado | JP2 | Manda lo guardado aunque arranque una copia vieja | B8, B9 |
| JP4 · Ejecución, historial y lo trabado | JP2 | Cada corrida dice cómo terminó. Lo trabado se cuenta una vez. Correr ahora deja un solo efecto | B1–B7, B10, B11 |
| JP5 · Pantallas | JP2 | Las dos vistas, el historial, la edición y la confirmación | F1–F3 |
| JP6 · Pruebas | JP4 y JP5 | Dos copias, dos versiones, 100.000 mensajes y cero consultas en reposo | S1, S2 |
| JP7 · Documentos y cierre local | JP6 | Ficha, manual, ayuda, QA y recorrido de cada entrega | S1, S2 |

### Qué espera de otros

| Qué | De quién | Frena |
|---|---|---|
| Orden de las migraciones | Ícono de la IA | Antes de integrar, B1 y B5 deben quedar en serie después de la migración del ícono |
| Su E1: canales, pantallas, textos, ayuda y control por área | Base de IA | Solo B7. La pantalla sale igual |
| Su E4: reportes de Plataforma y cambios con segundo factor | Base de IA | Solo B11 |

**Como mucho una migración abierta** de este desarrollo. La 1 lleva dos, en serie: la de B1 y después la de B5.

## Estado de las tareas

| Entrega | Código hecho | Falta |
|---|---|---|
| 1 · Ver | K1, B1 a B7, F1, F2 | — |
| 2 · Cambiar | K2, B8, B9, B10, F3 y, de B11, `platform_job_preview` y `jobs.reschedule@1` | `job_runs` (B11), los demás trabajos (B12) y S2: dos copias, recorrido y capturas |
| 3 · Casos | K3, B13, B14, F4 | S3: dos copias, recorrido y capturas |
| 4 · Intervenir | B15, B16 y F5 con los componentes que ya existen | Aprobar el tablero de F5 |

**Cómo quedó, donde se aparta de lo escrito:**
- **Una sola publicación.** B8 y B9 entran juntas: el servicio todavía no está publicado. Si se publica antes de integrarlas, van en dos pasos ([0060](../../../decisions/0060-dos-versiones-conviven.md)).
- **Un solo mensaje,** `platform.apply-scheduled-jobs`, aplica los horarios y corre un pedido.
- **En pausa** el trabajo conserva su calendario y cada vuelta queda Omitida. Solo manual y apagado llevan una fecha que no llega.
- **Dos pedidos antes de empezar** son la misma corrida, con un evento cada uno.
- **Los archivos se recuperan por lote,** no de a uno: el sistema no sabe cuál falló.
- **Los casos se juntan en memoria,** con un tope de 1.000 por fuente.
- **La lista de organizaciones** sigue en orden alfabético. Poner primero las que tienen algo frenado queda sin decidir.

## Entrega 1 · Ver

Se cierra cuando un operador contesta las preguntas en la pantalla y en el Asistente, y nadie más puede. **No cambia qué se borra ni cuándo.** Sí cambia dos cosas que se notan: una corrida con fallas pasa a verse en rojo en `/ops/hangfire`, y cada mensaje paga un índice más.

### K1 · Contrato de la 1

Escribir en `docs/contracts/openapi.json` las cinco rutas de la 1 ([spec](spec.md#contrato) y [ejemplos](spec-parte-contrato.md)), con sus dos controllers en `Api/Controllers/Platform/` devolviendo 501, y sumarlas a `OpenStageTemporary501Routes` y a `GrowingCollectionContractTests`. Acá nacen `platform.jobs.read` (la constante, lo que incluye y sus textos), los estados y motivos como enumeraciones, y los errores con su texto en los dos idiomas. Los ejemplos traen un trabajo de cada estado, uno sin datos, uno de otra versión y una vista sin nada trabado. En el front, `npm run contracts` y los dobles en `src/test/mocks`. **Prueba:** `RouteIsolationMatrixTests` y `contracts:check`. En K1, `PlatformListQueryCountTests` mide el historial provisional con y sin filtros. En B4 pasa a medir las corridas guardadas y se retiran los 501 de Horarios. En B6 se retiran los de Qué está trabado.

### Back

Rutas desde `src/ArquitecturaBaseMultitenant.`. (R) lleva revisión adversarial.

| Tarea | Qué hace y archivos | Copia de | Prueba dirigida |
|---|---|---|---|
| B1 · Historial y reparto (R) | `Domain/Platform/ScheduledJobRun.cs`, su configuración, repositorio y `ScheduledJobRunService`: empezar, terminar, omitir y borrar lo de más de 90 días. Una migración con la tabla y el reparto del permiso. Sus filas en el inventario de almacenamiento y en `TableRetention.txt` | La migración `PlatformOperatorIntegrationPermissions`. `NotificationReadRepository.DeleteExpiredAsync` | `ScheduledJobRunTests` nuevo: abre, cierra, omite y borra de a 500. El reparto, como `PlatformOperatorIntegrationUpgradeTests`: quien ve Auditoría, quien administra operadores, ambos y ninguno. La vuelta atrás no toca permisos ni eventos. `StorageLocationTests` |
| B2 · Cada trabajo dice cómo terminó (R) | `IScheduledJob.RunAsync` devuelve `ScheduledJobResult`. `ScheduledJobDispatcher` anota y deja en rojo lo que tuvo fallas. `SkipWhenRunningAttribute` anota la omisión. `CleanupDrain` ya devuelve si lo cortó el tiempo: suma las fallas. `TenantJobRunner` devuelve las dos cosas en lugar de solo anotarlas, y cada `*Job.cs` los junta | `AssistantRetentionProgress`, que ya cuenta fallas, omitidos y corte por tiempo | TR-01 a TR-03 en `ScheduledJobClusterTests`. `CleanupDrainTests`. Un caso por trabajo en su propia prueba: una organización falla y las demás terminan |
| B3 · Funciones y textos | `WorkFunction` y `IWorkFunctionContributor` en Application. `QueuedMessageDefinition` suma `Function` y `ResolvedBy`; `IScheduledJob`, `Function` y `Texts`. Un catálogo que valida al arrancar. Los textos de cada función y trabajo, en los recursos de su módulo | `QueuedMessageCatalog` y `ReportDatasetDefinition.Texts` | `WorkFunctionCatalogTests` nuevo: ninguno sin función, textos ni forma de resolverse. `CoreTextsNeutralTests`, `ModuleIsolationTests` y `ModuleRemovalGuideTests` |
| B4 · Leer los trabajos | `PlatformScheduledJobsController`, `PlatformScheduledJobService` y dos lectores: el de corridas y `ScheduledJobCalendarReader`, que lee `hangfire.hash`, el estado de lo último encolado en `hangfire.job` y si el bloqueo está tomado, con la conexión de EF | `PlatformAuditController` y `PlatformAuditService` | `PlatformScheduledJobTests` nuevo: TR-01, TR-03, TR-04 y TR-06. La próxima vez, igual a `GetRecurringJobs()`. Tres consultas en `PlatformListQueryCountTests` |
| B5 · Las funciones de lo trabado (R) | Una migración con `messaging.read_stuck_work` y sus índices, creados sin bloquear, y las dos que cuentan archivos y difusiones de todas las organizaciones, cada una con su política. La línea de Difusiones en `StorageCrossings.txt`: es la que cruza, por `platform.Tenants` | `messaging.has_work_signal` y su índice, en `DispatchWorkSignalIndex` | `StuckWorkFunctionTests` nuevo: TR-05, y que ninguna devuelva un identificador ni corra dentro de una organización. Que `mt_app` siga sin leer `dispatch`, como `DispatchOutboxMigrationTests`. Con 100.000 mensajes, plan por índice y menos de 500 ms. La vuelta atrás saca funciones e índices sin tocar un mensaje |
| B6 · Leer lo trabado (R) | `PlatformStuckWorkController`, `PlatformStuckWorkService` y `IWorkBacklogReader`, el puerto para lo que lee su dato propio: Correos y Archivos en el núcleo, Difusiones en WhatsApp y Avisos del tope en el Asistente. `DispatchHost` guarda el estado de cada cola, también las apagadas | `StoredFileCleanupReader` para la forma de llamar, `WhatsAppChannelReader` y `PlatformAuditService` | `PlatformStuckWorkTests` nuevo: TR-04 a TR-06, el orden, lo de más de 30 días y el tope de 1.000. Con el correo rechazado, no dice «al día». Cinco consultas. Si falla una, falla la vista |
| B7 · IA de la 1 | Conectar el contexto de la ficha de F1 al ícono. Registrar `PlatformJobReadSource` y `PlatformJobScreenSource`, con sus textos y ejemplos. Artículo `platform.jobs`, `CapabilityCoverage/jobs.tsv` y las preguntas en `TestFeatures/ChannelQuestions/jobs` | Lo que deje la Base de IA. `PlatformSecurityReadSource` | La batería de preguntas con el permiso y sin él. TR-04 por cada clave. Las dos reglas de [canales](spec-parte-canales.md#acciones-del-asistente), con una infracción de cada una |

**Detalles que no se pueden perder**

- **B1.** `Number` es una secuencia de la base, y es el número que ve la persona. Como excepción a la clave Guid de `Entity`, la propia secuencia es la clave del historial. La tabla nace con `RequestedAtUtc`, `StartedAtUtc` nulo y la referencia al evento, que recién se escriben en la 2. «Abierta» es solo la que tiene inicio.
- **B2.** Anotar corre en su propio alcance, con 3 segundos de tope, y nunca frena el trabajo: si falla, va al log. Quien empieza una corrida cierra la que haya quedado abierta del mismo trabajo, porque tiene el bloqueo.
- **B2.** El filtro de Hangfire es síncrono y no puede esperar al servicio. La omisión es un `INSERT` directo por la conexión del bloqueo, antes de cerrarla: una excepción a la regla de guardado que se escribe en su ficha.
- **B2.** El número de la corrida va en el ámbito del log, para encontrar qué organización falló. Los sobres que ya existen en Hangfire no cambian: `ScheduledJobDispatcher.RunAsync(id, ct)` conserva nombre y firma.
- **B4 y B6.** La palabra, si requiere atención y el orden se deciden en un solo lugar, `WorkStatePolicy`. Las funciones de PostgreSQL reciben los plazos y cuentan: no deciden. Las vistas, Inicio y el Asistente muestran lo que ya vino decidido.
- **B4.** «En curso» es una corrida abierta con el bloqueo `scheduled-job:<id>` tomado en `pg_locks`, filtrando por la base. Abierta y sin bloqueo es «Falló, se cortó».
- **B4.** Demorada: la próxima vez pasó hace más de 10 minutos, o lo último encolado lleva 10 minutos sin empezar. Hangfire adelanta la próxima vez al encolar. Lo que corrió sin dejar fila es «Sin datos».
- **B5.** Archivos abarca tanto `tenant.StoredFiles` como `platform.PlatformStoredFiles`, según el lado del pedido. Difusiones declara `WorkFunction.RequiredFeature`. Tanto sus pendientes como sus mensajes con organización consultan `platform.Tenants` y `platform.TenantFeatures`. Las señales globales se mantienen. Las funciones reutilizan las políticas de descubrimiento de `mt_owner`. Como `WithModule` es LINQ, la función SQL recibe el valor de entrada del catálogo y reproduce la regla por origen. `StuckWorkFunctionTests` compara sus resultados con `WithModule`.
- **B5.** Todo se mide desde `coalesce(delivery_at, inserted_at)`: ventana, plazos e índice. Lo que nadie tomó no se corta a las 24 horas. Si con volumen no entra, la vista lo dice.
- **B5.** La función recibe del catálogo qué mensajes se resuelven con otro y cómo ([tabla](spec-parte-catalogo.md#con-qué-se-da-por-resuelto-cada-mensaje)). La difusión sale del cuerpo sin devolverla. El plazo sin tomar suma el `EffectiveExecutionTimeout` de cada mensaje.
- **B5.** Parte de lo pendiente, con índices parciales y las [claves de publicaciones sin toma](spec-parte-contrato.md#datos). B1 instala los triggers para soltar el bloqueo de creación antes de cargar el histórico en B5. La tabla de eventos no se limpia. Cada índice cuesta una entrada por mensaje: medir el alta antes y después, y si pasa del 5 % probar uno de bloques.
- **B5 y B6.** Difusiones y Avisos del tope dejan afuera las organizaciones suspendidas o con el módulo apagado. Los dos lectores filtran con `WithModule`, que ya existe: es la misma condición con que hoy un aviso no se manda. Los de un espacio personal cuentan.
- **B6.** No se atrapa la falla de una fuente para seguir: la vista diría «al día».

### Front

| Tarea | Qué hace y archivos | Copia de | Prueba dirigida |
|---|---|---|---|
| F1 · Horarios | «Trabajos» en `src/layouts/navigation/platform.ts`. En `src/areas/platform/jobs`, `/plataforma/trabajos`: el selector de dos vistas, la lista, la ficha rápida y el historial en `?trabajo=`. En B7, con E1 de la Base de IA, la ficha le pasa el trabajo a `useAssistantContext`. En `PlatformToResolve.tsx`, el grupo Trabajos, primero ([orden](../../plan-de-desarrollo.md#seis-desarrollos-en-tandas)): si su consulta falla, los otros siguen. `platformJobs.json` en es y en | `JP1-Tareas` y `JP1-Historial` en «Solo consulta», `ARQ-Horarios` y `ARQ-Inicio`. `SecurityAuditPage.tsx` y el `SegmentedControl` de Chats | `JobsPage.test.tsx`: cada palabra de estado, buscar, filtrar, volver al mismo lugar, recargar la ficha, una cuenta en otra zona donde cambia el día, sin permiso, sin datos y una entrada de menú que aparece solo con el permiso |
| F2 · Qué está trabado | `/plataforma/trabajos/trabados`, el detalle de una función y `/plataforma/trabajos/tecnico` | `ARQ-Resumen` y `ARQ-Diagnostico`. `QuickDetail.tsx` y `DetailGrid.tsx` | `StuckWorkPage.test.tsx`: orden, los dos filtros, buscar «código» desde el filtro de atención y encontrarlo, todo al día, error que no dice «al día», y 20 idas y vueltas sin pedidos en reposo |

Buscar mira todas las funciones y también lo que incluyen, aunque el filtro esté puesto. «Ver por organización» no va en la 1: aparece con la 3 y su permiso.

### S1 · Comprobar y cerrar la 1

| Prueba | Qué tiene que dar |
|---|---|
| Dos copias, una de la versión anterior | La vieja corre sin anotar y se ve «Sin datos». La nueva no pierde ninguna corrida |
| 100.000 mensajes, 100 organizaciones y una con el 90 % | Tres y cinco consultas por vista, y menos de 500 ms |
| La tabla de corridas bloqueada | El trabajo corre igual y espera como mucho 3 segundos por anotación |
| Diez minutos con la pantalla cerrada, y quieta | Cero consultas nuevas en `pg_stat_statements` |
| RabbitMQ apagado y, aparte, Redis apagado, como en `DispatchHealthTests` y `HealthCheckTests` | Las dos vistas contestan. Lo que espera se ve Demorada y deja de contar al volver |
| Volver a la versión anterior con los datos puestos | Todo sigue andando y no se pierde nada |
| Quitar un módulo en una base vacía. Aparte, apagarlo en una organización | Se van sus trabajos, funciones y textos. Lo demás sigue. Apagado, lo de esa organización no cuenta |
| E2E real y recorrido en los dos anchos | Las preguntas en la pantalla y en el Asistente |
| Galería en las cuatro marcas, y los textos en los dos idiomas | Igual a los tableros aprobados. El inglés dice lo mismo |

### Cómo arrancar cada parte

**Contrato y back.**

> Leé la spec con sus partes, este plan y, antes de escribir, [lo que se reusa del código adelantado](spec-parte-cierre.md#qué-se-reusa-del-código-adelantado). Contrastá «Qué verificar al arrancar» con `main` y anotá solo lo que cambió. Cerrá K1 antes de empezar el front y avisale al coordinador. Después B1 a B6 en orden, cada una con su prueba y el build. B7, cuando la E1 de la Base de IA esté en `main`. No toques el front ni uses proveedores reales.

**Front.**

> Con K1 en `main`, hacé F1 y F2 con respuestas de prueba. Copiá los tableros aprobados. Mostrá solo lo que manda el servidor: los nombres, los motivos y los dos renglones no se escriben en el front, salvo las palabras de estado.

## Entrega 2 · Cambiar 7, 8 y 14

**Antes de programarla,** decir en un solo lugar qué publica cada contrato. El de la [etapa 10](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma) describe las mismas rutas que K2. La limpieza de comentarios (el 10) es `integrations.feedback-retention`.

**Dos publicaciones, en este orden.** B8 trae todo lo que hay que saber leer, y nadie lo escribe todavía. Recién cuando todas las copias tienen B8 entra lo demás ([0060](../../../decisions/0060-dos-versiones-conviven.md)). En local alcanza con dos PR seguidos.

| Tarea | Qué hace y archivos | Copia de | Prueba dirigida |
|---|---|---|---|
| K2 · Contrato de la 2 | `next-runs`, `PUT` y `POST runs`, con sus errores y ejemplos. Nacen `manage` y `run` | K1 | `RouteIsolationMatrixTests`. Las dos escrituras en `CoreSensitiveWrites` |
| B8 · Leer lo guardado (R) | `ScheduledJobPolicy` con su tabla. `ScheduledJobCatalogSync` programa lo guardado y usa el horario del código solo si no hay nada. El despachador mira si le toca. En la misma migración, la ruta del mensaje que aplica un cambio y del que corre un pedido, con sus consumidores, y los tipos de evento nuevos | `ScheduledJobPolicy.AllowsExecution` de ArquitecturaBase, solo como referencia. `AssistantBudgetRecheckRoute` para la ruta | TR-07 en `ScheduledJobClusterTests` |
| B9 · Guardar (R) | `platform.jobs.manage` en `RequiringRecentProof`. Validar, comparar la versión, guardar, dejar el `SecurityEvent` y el mensaje que aplica el cambio, todo en una transacción. Las tres próximas veces, con el paquete Cronos: Hangfire lo trae adentro y no lo expone | `PlatformSettingsService` y `PlatformSettingsAuditWriter` | TR-07 y TR-08. Las tres veces, iguales a las que después programa Hangfire. Hora repetida, hora que no existe, semana sin días, pausa de más de siete días en el 8 y el 14, dos operadores y la caída entre guardar y aplicar |
| B10 · Correr ahora (R) | `platform.jobs.run`, también en `RequiringRecentProof`. Guarda juntos el pedido, su evento y el mensaje que lo corre. La corrida que empieza toma todos los pedidos pendientes de ese trabajo | `DurableIdempotencyService` | TR-08, con cada trabajo protegido |
| B11 · IA de la 2 | `platform_job_preview`, la acción `jobs.reschedule@1` con `ConfirmIn = Screen` y el reporte `job_runs`, en `ScheduledJobRunDatasetSource`. Correr ahora sigue excluido, con su motivo | Lo que deje la Base de IA | Preguntas 10 y 11. `AssistantActionDeclarationTests` |
| F3 · Editar, frenar y correr | Las pantallas aprobadas D58 a D64, con la advertencia de cada trabajo | `JP1-Horario`, `JP1-Manual`, `JP1-Desactivada`, `JP1-Ejecutar`, `JP1-Aceptada` y `JP1-Incierta`. `PlatformSettingsPage.tsx` | Borrador que sobrevive a un 409, guardar no corre, solo ver, solo cambiar, solo correr y respuesta perdida |
| S2 · Comprobar y cerrar la 2 | Dos copias y dos versiones, medir una pasada diaria y otra después de siete días en pausa | S1 | TR-07 y TR-08 de punta a punta |

**Detalles que no se pueden perder**

- **B8.** Le toca si hay un pedido sin vencer, o si pasó una hora del horario guardado desde la última corrida **terminada**. Así no omite un pedido a mano ni lo que Hangfire retoma cuando una copia se apaga a la mitad.
- **B8.** Una copia anterior a B8 comparte la cola y corre sin mirar. Por eso las dos publicaciones, y en TR-07 la copia vieja es una que ya tiene B8.
- **B8.** Un horario que cambia en el código ya se acomoda solo: al salir la última copia vieja queda el nuevo, y su primera corrida puede tardar hasta un día (`ScheduledJobClusterTests`). El que elige un operador, no: la copia vieja se lo pisaría.
- **B9 y B10.** Después del commit no se hace nada a mano: el mensaje guardado asegura que se aplique o se corra aunque la copia se caiga. A pedido, en pausa o apagado, el trabajo queda en el calendario con una fecha que no llega.
- **B10.** Al empezar se vuelve a mirar que el operador siga activo y con permiso, que no hayan pasado 10 minutos y que el trabajo no esté frenado. Si no, Omitida. El evento se guarda también cuando el pedido se une a otra corrida.

**La enmienda que pide la 2** ya está escrita en la [0076](../../../decisions/0076-mensajeria-y-trabajos-programados.md#enmiendas):
- §1: «Correr un trabajo a pedido es la excepción a “lo que sale de un hecho no se encola en Hangfire”: lo dispara un mensaje guardado con el pedido»;
- §5: «El horario puede salir de lo guardado, en la zona elegida. El catálogo repone el del código solo si no hay nada guardado»;
- §7: «Cambiar un horario y correr un trabajo se hacen desde Trabajos, con su permiso, segundo factor, motivo y evento. `/ops/hangfire` sigue de solo lectura».

**Los demás, de a uno (B12).** Cada trabajo se habilita con su ficha cumplida: su fila de la [matriz](../../despliegue/10-contrato/plan.md#matriz-por-tarea), sus modos, su advertencia y su prueba. El 9 y el 10 ya están separados. El 15, con altas y bajas que se recuperan solas. El 16, con pausa de hasta siete días. El 17 y el 19 ya tienen la capacidad medida (`CleanupCapacityTests`). El 20, con intervalo de 1 a 24 horas, que no entra en un cron y pide su propio cálculo. Los plazos y sus simuladores son de Configuración y tienen un solo dueño.

### Horarios desde Plataforma

- **Frecuencia:** todos los días o algunos, a una hora y en una zona, como lunes y jueves a las 03:00 de Buenos Aires. Los intervalos, solo donde se admiten.
- **Modos:** automático; a pedido, sin próxima vez; en pausa, con su fin; y apagado, que tampoco acepta «Correr ahora». Cada trabajo admite los suyos.
- **Lo que se hace por evento no tiene horario.** Se dice qué lo dispara y dónde se cambia su plazo.

## Entrega 3 · Casos de una organización

| Tarea | Qué hace y archivos | Copia de | Prueba dirigida |
|---|---|---|---|
| K3 · Contrato de la 3 | Las tres rutas de [casos](spec-parte-casos.md#contrato). Nace `inspect` | K1 | `RouteIsolationMatrixTests`, que manda el encabezado y no da por buena la de un caso |
| B13 · Entrar con motivo (R) | La referencia firmada, el evento de «Plataforma» y volver a entrar en cada lectura sin dejar otro. La función de `dispatch` por organización, que toma el dueño de los pedidos que viajan sin ella | `PlatformActionGuard` y `messaging.can_rescue_file` | TR-09, con dos organizaciones |
| B14 · Los tres lectores (R) | `IStuckWorkCaseReader` de Archivos en el núcleo, de Difusiones en WhatsApp y de Avisos del tope en el Asistente, todos desde una fila filtrada por la organización | `WhatsAppBroadcastSettlementWriter`, `AssistantBudgetNotifier` y `StoredFileCleanupService`, solo para leer los mismos datos | TR-09 con los tres tipos. Lote a medias, difusión frenada y aviso sin nadie que lo reciba. Módulo quitado y módulo apagado |
| F4 · Organización, caso y envíos | Las tres pantallas, y «Ver por organización» en el detalle de una función | `ARQ-Colas`, `ARQ-Operacion` y `ARQ-Salidas` | Cambiar de organización pide otro motivo. Sin «Ver organizaciones». Al volver, el mismo lugar. Permiso quitado |
| S3 · Comprobar y cerrar la 3 | Aislamiento con dos organizaciones y dos copias | S1 | TR-09 de punta a punta |

## Entrega 4 · Intervenir

Se planifica al terminar la 3, con casos reales a la vista. Primero se comprueba si la recuperación a mano sigue haciendo falta.

| Tarea | Qué hace | Prueba dirigida |
|---|---|---|
| B15 · Tomar y conciliar (R) | [Órdenes con vista previa](spec-parte-casos.md#intervenir-entrega-4), versión y evidencia | Dos operadores, vista previa vencida y permiso quitado |
| B16 · Recuperar archivos (R) | Volver a pedir el borrado de lo que falta de un lote | TR-10 |
| F5 · Revisar y confirmar | `ARQ-Revisar` y `ARQ-Confirmar`, rehechas y aprobadas | Doble clic, nada para recuperar y resultado a medias |

## Verificación de la etapa

| Caso | Tareas responsables |
|---|---|
| [TR-01](spec.md#aceptación-de-contrato) | B1, B2, B4, F1 y S1 |
| [TR-02](spec.md#aceptación-de-contrato) | B2 y F1 |
| [TR-03](spec.md#aceptación-de-contrato) | B2, B4 y S1 |
| [TR-04](spec.md#aceptación-de-contrato) | K1, B4, B6, B7, B11, F1 y F2 |
| [TR-05](spec.md#aceptación-de-contrato) | B3, B5, B6 y F2 |
| [TR-06](spec.md#aceptación-de-contrato) | B3, B4, B6 y S1 |
| [TR-07](spec.md#aceptación-de-contrato) | B8, B9, F3 y S2 |
| [TR-08](spec.md#aceptación-de-contrato) | B9, B10, F3 y S2 |
| [TR-09](spec-parte-casos.md#aceptación-de-contrato) | B13, B14, F4 y S3 |
| [TR-10](spec-parte-casos.md#aceptación-de-contrato) | B16 y F5 |

### Documentos de cada entrega

- **Ficha** `docs/features/plataforma-trabajos.md`, con la matriz vigente, «Carpetas» y «Lo verifica». La de Auditoría suma los eventos nuevos en la 2.
- **Manual** `docs/manual/plataforma/trabajos.mdx`, con «Para probar» y capturas reales, y su caso en `docs/manual/pruebas/plataforma.mdx`. «Ubicá el pedido» suma los reclamos de soporte: «no me llega el código», «mi difusión no salió» y «subí un documento y no lo leyó».
- **Técnica:** [Hangfire](../../../architecture/hangfire.md) y [salud y operación](../../../despliegue/salud-y-ops.md) mandan primero al panel, y la regla de [trabajos de fondo](../../../rules/trabajos-de-fondo.md) suma que cada trabajo devuelve cómo terminó y declara su función. Los plazos técnicos nuevos van a [lo que se queda en archivos](../../../despliegue/en-pantalla.md#lo-que-se-queda-en-archivos-y-por-qué).
- **En destino,** con la etapa 10: dos revisiones activas y un relevo.

### Riesgos y cómo se cuidan

| Riesgo | Qué lo cuida |
|---|---|
| Datos personales | La 1 no guarda ni muestra ninguno. En la 2, quién hizo qué queda solo en Auditoría, y lo sensible no se deja de borrar más de siete días. En la 3, referencias sin nombre ni teléfono |
| Dos versiones | Tablas y funciones aditivas. Se lee antes de escribir. Volver atrás deja la tabla sin uso, sin borrar nada |
| Volumen | 37 corridas por día y 90 días. Lo trabado se cuenta con índice y con tope |
| Decir «al día» sin saberlo | Cuatro funciones leen lo suyo, «Sin datos» y error entero. Lo prueban TR-02, TR-05 y F2 |

## Criterio para revisar los demás jobs

Revisar cada responsabilidad por separado según [trabajos de fondo](../../../rules/trabajos-de-fondo.md): qué la origina, cuándo debe ocurrir, qué la invalida y cómo se recupera.

| Cuándo hay trabajo | Mecanismo | Ejemplo |
|---|---|---|
| Un cambio exige actuar ahora | Encolar en la transacción y entregar por RabbitMQ al confirmar | Despertar el envío de los mensajes del Outbox |
| Un evento fija un vencimiento o un reintento | Encolar un mensaje diferido con identidad y fecha en la misma transacción. Revalidar al recibir | Ejecutar una baja al terminar su gracia |
| El calendario exige mantenimiento por lotes o una conciliación indispensable | Mantener Hangfire con exclusión entre copias y justificar la frecuencia | Limpiar cada día los envíos terminados |

Si un trabajo mezcla responsabilidades, separar las que pueden dispararse por evento. Un barrido no se retira sin equivalencia, conciliación de lo pendiente, recuperación, convivencia de dos versiones y reversión sin repetir efectos. Mientras siga activo, una prueba que lo ejecuta no demuestra el relevo: las pruebas de corte corren con el barrido apagado. El cierre de los 20 lo lleva el punto 7. Al 26/12/2026 quedan 14 por reloj: 13 una vez por día y el 20 una vez por hora. El 2, el 4, el 11, el 12, el 13 y el 18 ya salen por RabbitMQ.

### Jobs

Cada ficha `job-*.md` de esta carpeta tiene su decisión, sus defectos y sus pruebas. El 4 y el 5 comparten la suya. Están enlazadas en el [índice del área](../README.md), con la [retención del transporte](retencion-del-transporte.md), que no se programa. Cuando nombran B6 o B13, hablan del plan de la etapa 10, no de las tareas de este.

## Cambios al contrato

El ícono de la Base de IA ya está disponible. La ficha de Horarios usa `platform.jobs.detail` para que la misma dirección tenga preguntas distintas con un trabajo elegido. El acceso y el permiso son los de la lista.

La batería de B7 comprueba los turnos escritos. Queda pendiente repetirla con voz cuando la Base de IA permita grabar en Plataforma. Hoy el grabador y el endpoint de audio se ofrecen solo en Empresa.

La pregunta 3 distingue corridas parciales y fallidas. La consulta agrupa ambas en un solo viaje y las lecturas del Asistente exponen `partialLast30Days` por separado. La lista y la ficha suman `lastExecutionAtUtc` para la fecha que dejó otra versión. La hora diaria usa `HH:mm:ss`. Personas, organizaciones y fallas tienen su propio indicador de tope ([contrato](spec-parte-contrato.md)).


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../rules/documentacion.md) | Sí | T1 · K2 y K3 para que el operador gestione horarios y consulte casos | PlatformScheduledJobsController.cs | TR-07 y TR-09 con permisos separados | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformWorkCaseService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformWorkCaseTests.cs · Un operador cambió un horario y otro consultó una organización con su permiso |
| ★ [Qué queda afuera](../../../rules/capas-y-flujo.md) | Sí | T2 · Excluir pausar o reanudar colas, reenviar mensajes y despliegue | spec-parte-casos.md | Ninguna ruta reenvía ni frena una cola |  |
| ★ [Qué puede fallar](../../../rules/result-y-errores.md) | Sí | T3 · Contener repetición y cruce de organizaciones | PlatformActionGuard.cs | TR-08 y TR-09 | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformWorkInterventionService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformWorkCaseTests.cs · La referencia de Norte no abrió nada de Sur y la repetición devolvió lo mismo |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../rules/modulos.md) | Sí | T4 · Mantener Trabajos en el núcleo | PlatformScheduledJobService.cs | Catálogo sin módulos opcionales | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformRegistration.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/ModuleIsolationTests.cs · El núcleo no nombra módulos |
| ★ [Se quita sin romper nada](../../../rules/modulos.md) | Sí | T5 · Quitar lectores con su módulo | PlatformStuckWorkService.cs | Sin módulo, ni caso ni herramienta accesible por nombre |  |
| ★ [A quién necesita y quién lo necesita](../../../rules/modulos.md) | Sí | T6 · Conectar auditoría y catálogo, con lectores por módulo | PlatformActionGuard.cs | TR-09 sin lector da solo estado de cola | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/WorkCaseResolver.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformWorkCaseTests.cs · Sin lector propio el caso muestra solo lo de la cola |
| ☆ [Se prende por organización](../../../rules/modulos-habilitados.md) | No | El panel es de Plataforma. Cada lectura respeta los módulos de la organización |  |  | Revisado · El panel sigue siendo de Plataforma. Los lectores respetan el módulo de cada organización |
| ☆ [Podría separarse como servicio](../../../rules/capas-y-flujo.md) | No | El panel usa permisos y eventos de la API en la misma operación |  |  | Revisado · El evento y el cambio se guardan en la misma transacción |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../rules/multitenancy.md) | Sí | T7 · Separar políticas centrales de filas de cada organización | ScheduledJobRunConfiguration.cs | TR-09 sin datos cruzados aun en tablas centrales | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/20270102173157_PlatformWorkCases.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformWorkCaseTests.cs · Ningún dato cruzado entre dos organizaciones |
| ★ [Permisos](../../../rules/permisos.md) | Sí | T8 · Separar read, manage, run, inspect, review y recover | PlatformPermissions.cs | TR-04 y revocación entre lecturas | Hecho · src/ArquitecturaBaseMultitenant.Domain/Authorization/PlatformPermissions.cs · tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Authorization/PermissionInclusionsTests.cs · Cinco permisos separados que incluyen la lectura |
| ★ [Base y migración, con dos versiones a la vez](../../../rules/persistencia-ef.md) | Sí | T9 · B8 lector primero y B9 escritor después | ScheduledJobCatalogSync.cs | TR-07 con dos versiones |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../rules/datos-personales.md) | Sí | T10 · Excluir contenido, teléfonos y montos de casos e historial | StuckWorkModels.cs | TR-09 sin datos personales ni copias para exportar | Hecho · src/ArquitecturaBaseMultitenant.Application/Models/Platform/WorkCaseModels.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformWorkCaseTests.cs · La respuesta no trae teléfonos, nombres ni archivos |
| ★ [Auditoría](../../../rules/auditoria.md) | Sí | T11 · Registrar cambio, ejecución y apertura con motivo | PlatformActionGuard.cs | Un evento por apertura antes de leer | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformWorkAuditWriter.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformJobScheduleTests.cs · Cada cambio dejó su evento en la misma transacción |
| ★ [Crecimiento e históricos a diez años](../../../rules/ciclo-de-vida.md) | Sí | T41 · Crecimiento ilimitado de eventos de Auditoría, unos 600 B por intervención. El seguimiento de casos y las corridas son limitados, 400 B por fila, y hay como mucho una fila de horario por trabajo · Escala 10 años a 50 intervenciones diarias, 182.500 eventos y 105 MiB. Seguimiento, 4.500 filas vigentes. Corridas, 3.400 filas · Operación los casos miran los últimos 30 días, hasta 1.000 por fuente, y salen por cursor · Historia las corridas por cursor y lo intervenido en Auditoría, por período · Índices pendientes parciales de dispatch, caso con función y fecha del seguimiento, sin índices nuevos en tablas existentes · Retención seguimiento y corridas 90 días, purga al escribir, y eventos según la política de Auditoría · Aislamiento cada función de la base exige que la organización pedida sea la activa | StuckWorkFunctionTests.cs | Volumen de 100.000 mensajes con una organización que concentra el 90 %, en menos de 500 ms y sin recorrer la tabla | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/20270102173157_PlatformWorkCases.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Persistence/StuckWorkFunctionTests.cs · Con 100.000 mensajes, los casos de la organización con el 90 % salieron en menos de 500 ms |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../rules/validacion.md) | Sí | T12 · Validar horario, modo y plazo por trabajo | ListScheduledJobRunsRequestValidator.cs | TR-07 rechaza fechas y modos incompatibles | Hecho · src/ArquitecturaBaseMultitenant.Application/Validation/Platform/ScheduledJobPolicyRequestValidators.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformJobScheduleTests.cs · Modos, pausas y trabajos protegidos rechazados sin dejar rastro |
| ★ [Dos personas a la vez y no repetir](../../../rules/concurrencia.md) | Sí | T13 · Exigir versión y clave de ejecución | DurableIdempotencyService.cs | TR-08 doble clic y conflicto | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformJobScheduleService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformJobScheduleTests.cs · Dos pedidos fueron una corrida y la versión vieja dio 409 |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../rules/fechas-y-zonas.md) | Sí | T14 · Aplicar zona elegida y devolver instantes UTC | ScheduledJobModels.cs | Hora ausente y repetida en TR-07 | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Scheduling/ScheduledJobScheduler.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformJobScheduleTests.cs · Hora repetida y hora inexistente iguales a las de Hangfire |
| ☆ [Límites que se cambian en pantalla](../../../rules/validacion.md) | No | Las retenciones se administran en Configuración, fuera de K2 y K3 |  |  | Revisado · Los plazos siguen en Configuración. Siete días de pausa y 15 minutos de consulta son límites de seguridad |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../rules/documentacion.md) | Sí | T15 · Respetar JP1 y ARQ de consulta aprobados | jp1-cotejo-de-tableros.md | F3 y F4 en los dos anchos |  |
| ★ [Textos y traducciones](../../../rules/textos-y-traducciones.md) | Sí | T16 · Traducir los textos de cada permiso y estado | platformJobs.json | Paridad es y en | Hecho · src/ArquitecturaBaseMultitenant.Application/Resources/Permissions.resx · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Resources/ResourceParityTests.cs · Los dos idiomas con las mismas claves |
| ★ [Paginado, búsqueda y filtros](../../../rules/paginado-y-busqueda.md) | Sí | T17 · Vincular cursores a la consulta y sus filtros | PlatformScheduledJobsController.cs | TR-09 rechaza el cursor ajeno | Hecho · front/src/areas/platform/jobs/pages/WorkCasesPage.tsx · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformWorkCaseTests.cs · El cursor de otra consulta dio 404 |
| ★ [Celular y accesibilidad](../../../rules/tests.md) | Sí | T18 · Mantener foco y posición al volver | StuckWorkPage.tsx | Teclado y axe en F3 y F4 |  |
| ☆ [Marca](../../../rules/integrarse-con-lo-comun.md) | Sí | T19 · Usar el marco existente de Plataforma | JobsPage.tsx | Galería de las cuatro marcas |  |
| ☆ [Inicio](../../../rules/integrarse-con-lo-comun.md) | Sí | T20 · Conservar resumen agregado sin casos privados | PlatformToResolve.tsx | TR-04 sin acceso no muestra pendientes |  |
| ☆ [Ver cambios sin recargar](../../../rules/concurrencia.md) | No | Actualizar solo a pedido y al abrir, sin refresco periódico |  |  | Revisado · Las pantallas releen al abrir y después de cada acción |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../rules/integrarse-con-lo-comun.md) | Sí | T21 · Mantener Para resolver sin avisos nuevos | PlatformToResolve.tsx | Un fallo no tapa los demás grupos |  |
| ☆ [Correo](../../../rules/emails.md) | No | No se envía correo desde estos paneles |  |  | Revisado · Ningún recorrido manda correo |
| ☆ [WhatsApp](../../../rules/integrarse-con-lo-comun.md) | No | Consultar casos no contacta a destinatarios |  |  | Revisado · Ningún recorrido le escribe a un destinatario |
| ☆ [Recordatorios y demoras](../../../rules/trabajos-de-fondo.md) | No | El calendario ejecuta trabajos, no crea recordatorios |  |  | Revisado · No se crearon recordatorios |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../rules/capas-y-flujo.md) | Sí | T22 · B11 para previsualizar el horario con permiso | PlatformJobReadSource.cs | Preguntas 10 y 11 | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformJobReadSource.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Assistant/ReadCapabilityCatalogTests.cs · La lectura quedó publicada con su permiso |
| ★ [Pedir que lo haga](../../../rules/capas-y-flujo.md) | Sí | T23 · B11 para preparar el cambio solo en pantalla | spec-parte-canales.md | No corre ni guarda por IA | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformJobActionSource.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/BackgroundJobs/PlatformJobActionSourceTests.cs · Prepara solo lo que la pantalla puede guardar y no ejecuta |
| ★ [Ícono en la pantalla](../../../rules/capas-y-flujo.md) | Sí | T24 · Conservar contexto de trabajo sin referencias privadas | PlatformJobScreenSource.cs | TR-04 al perder permiso |  |
| ★ [Usarlo desde Claude u otra IA](../../../rules/integrarse-con-lo-comun.md) | Después | E5 · Identificar al operador externo solo para consultas, sin casos ni escrituras |  |  | Derivado · E5 |
| ★ [Ayuda](../../../rules/documentacion.md) | Sí | T25 · Actualizar ayuda del artículo platform.jobs | PlatformJobScreenSource.cs | Pregunta 5 y enlaces según permiso |  |
| ★ [MCP](../../../rules/api-http.md) | Después | E5 · Exponer solo lecturas permitidas según spec-parte-canales, sin ejecutar |  |  | Derivado · E5 |
| ☆ [Por WhatsApp](../../../rules/permisos.md) | Después | E5 · Reconocer operador por WhatsApp sin permisos adicionales |  |  | Derivado · E5 |
| ☆ [Reportes](../../../rules/paginado-y-busqueda.md) | Después | B11 · Reporte de corridas agregado sin motivos |  |  | Derivado · B11 |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../rules/rabbitmq.md) | Sí | T26 · Aplicar cambios por mensaje transaccional | ScheduledJobCatalogSync.cs | TR-08 tras caída sin repetir el efecto | Hecho · src/ArquitecturaBaseMultitenant.Application/Models/Platform/ApplyScheduledJobs.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformJobScheduleTests.cs · El mensaje repetido no volvió a ejecutar |
| ☆ [Hangfire](../../../rules/trabajos-de-fondo.md) | Sí | T27 · Conservar calendario común sin barridos nuevos | ScheduledJobDispatcher.cs | TR-07 al reiniciar copias | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Scheduling/ScheduledJobCatalogSync.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformJobScheduleTests.cs · Lo guardado sobrevivió a una copia que declara otro horario |
| ☆ [Caché en Redis](../../../rules/cache.md) | No | No almacenar permisos ni consultas de casos en caché |  |  | Revisado · No se guarda nada en caché |
| ☆ [Cuotas](../../../rules/cuotas.md) | Sí | T28 · Usar el perfil de rutas de Plataforma | PlatformStuckWorkController.cs | Verificar cuota por ruta con la matriz |  |
| ☆ [Archivos](../../../rules/archivos.md) | Sí | T29 · Leer estado agregado de archivos liberados | StoredFileCleanupReader.cs | TR-09 sin exponer nombres ni borrar | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers/FileBatchCaseReader.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformWorkCaseTests.cs · Contó el lote sin nombrar archivos |
| ☆ [Formularios](../../../rules/integrarse-con-lo-comun.md) | No | El trabajo 14 administra sesiones vencidas, no cambia formularios |  |  | Revisado · No se tocaron los formularios |
| ★ [Paneles de Plataforma, si hay trabajos](../../../rules/trabajos-de-fondo.md) | Sí | T30 · Ofrecer controles solo a los trabajos habilitados | JobsPage.tsx | TR-08 devuelve 422 para protegidos | Hecho · front/src/areas/platform/jobs/components/JobControls.tsx · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformJobScheduleTests.cs · Los trabajos protegidos dieron 422 |
| ★ [Registros](../../../rules/logs.md) | Sí | T31 · Omitir referencia, motivo y datos privados en logs | PlatformActionGuard.cs | Revisar trazas en TR-09 |  |
| ★ [Volumen y varias copias](../../../rules/rendimiento.md) | Sí | T32 · Consultar por demanda y limitar las páginas | PlatformStuckWorkService.cs | S2 y S3 con dos copias y reposo |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../rules/capas-y-flujo.md) | Sí | T33 · Mantener controlador, servicio y lector separados | PlatformScheduledJobsController.cs | Pruebas de arquitectura por capa | Hecho · src/ArquitecturaBaseMultitenant.Api/Controllers/Platform/PlatformWorkCasesController.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/ControllerServiceRepositoryTests.cs · Las capas se respetan |
| ★ [SOLID y responsabilidades](../../../rules/capas-y-flujo.md) | Sí | T34 · Separar políticas y adaptadores de cada módulo | WorkStatePolicy.cs | TR-09 lectores independientes | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/WorkCaseScopeVerifier.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/ServiceDependencyCountTests.cs · Ninguna clase pasa el tope de dependencias |
| ★ [Patrones y piezas que ya existen](../../../rules/duplicacion.md) | Sí | T35 · Reutilizar guarda e idempotencia | PlatformActionGuard.cs | Evento único y reentrega | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformActionGuard.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/DuplicateCodeTests.cs · Sin copias nuevas |
| ★ [Inyección de dependencias](../../../rules/capas-y-flujo.md) | Sí | T36 · Registrar lectores desde su módulo | WhatsAppInfrastructureModule.cs | Retirar módulo sin romper el núcleo | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/WhatsAppInfrastructureModule.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/ModuleIsolationTests.cs · Cada módulo registra su lector |
| ☆ [Librería antes que código propio](../../../rules/duplicacion.md) | Sí | T37 · Usar Cronos en B9 sin construir calendario | ScheduledJobCatalogSync.cs | Comparar tres fechas con Hangfire | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Scheduling/ScheduledJobScheduler.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformJobScheduleTests.cs · Los turnos calculados con Cronos coinciden con Hangfire |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../rules/tests.md) | Sí | T38 · Cubrir conflictos, duplicados y accesos ajenos | PlatformScheduledJobTests.cs | TR-07 a TR-09 con dobles y luego integración | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/WorkCaseFollowUpBuilder.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformWorkCaseTests.cs · Dos operadores, cruces y repeticiones |
| ★ [Manual y documentación](../../../rules/documentacion.md) | Sí | T39 · Contrastar manual y contrato con lo habilitado | trabajos.mdx | Pasos de verificación de cada entrega | Hecho · docs/manual/plataforma/trabajos.mdx · tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverageTests.cs · Cada ruta tiene su canal o su motivo |
| ★ [Qué se le muestra a Ezequiel](../../../rules/tests.md) | Sí | T40 · Mostrar cambios y casos con datos ficticios | spec-parte-cierre.md | F3 y F4 con motivo y permisos |  |
