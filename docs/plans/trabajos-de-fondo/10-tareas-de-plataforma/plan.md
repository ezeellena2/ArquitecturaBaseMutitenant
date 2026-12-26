# Trabajos de Plataforma · Plan

_Fecha de origen · 2026-12-18 · rehecho el 2026-12-26_

**Estado:** pendiente · Un solo desarrollo para los dos paneles, el de trabajos automáticos (decisión 319) y el de colas. Es un desarrollo común: no espera la etapa 10. **No se programa hasta que lo avise el coordinador.** [Hoja de ruta](../../plan-de-desarrollo.md).

**Spec:** [Traspaso 22, decisión 319](../../traspasos/22/spec.md) · [Matriz por tarea](../../despliegue/10-contrato/plan.md#matriz-por-tarea) · [Calendario](../10-mensajeria/plan.md).

**Especificación completa:** [spec.md](spec.md), [catálogo](spec-parte-catalogo.md), [canales y preguntas](spec-parte-canales.md) y [casos de una organización](spec-parte-casos.md).

## Forma de trabajo

Contrato primero y después back y front a la par, con respuestas de prueba. Cada entrega entra sola a `main` y sirve sin la que sigue. La 1 va en un solo chat. La 2 y la 3 pueden ir en dos, porque tocan archivos distintos.

| Paso | Espera | Salida comprobable | Tareas |
|---|---|---|---|
| JP0 · Inventario | T22 y J3 | Hecho para los 20 trabajos. Al arrancar se vuelve a contrastar con lo que dejó el punto 7 | — |
| JP1 · Producto | JP0 | Hechas las decisiones y las 13 parejas ([cotejo](jp1-cotejo-de-tableros.md)). Falta aprobar las seis `ARQ` de consulta | — |
| JP2 · Contrato | JP1 | Rutas, permisos, textos, ejemplos y dobles. Es propio: no espera el K1 de almacenamiento | K1, K2, K3 |
| JP3 · Horario guardado | JP2 | Manda lo guardado aunque arranque una copia vieja | B8, B9 |
| JP4 · Ejecución e historial | JP2 | Cada corrida dice cómo terminó. Correr ahora deja un solo efecto | B1, B2, B10 |
| JP5 · Pantallas | JP2 | Las dos vistas, el historial, la edición y la confirmación | F1–F4 |
| JP6 · Pruebas | JP4 y JP5 | Dos copias, dos versiones, 100.000 mensajes y cero consultas en reposo | S1, S2 |
| JP7 · Documentos y cierre local | JP6 | Ficha, manual, ayuda, QA y recorrido de cada entrega | S1, S2 |

### Qué espera de otros

| Qué | De quién | Frena |
|---|---|---|
| K1 y Carpetas en `main` | Almacenamiento y Carpetas | Todo el código. Tocan `openapi.json`, el menú y el inventario |
| El punto 7 cerrado | Codex y el chat del punto 7 | B2 y B3: tocan los mismos trabajos |
| `Exposure`, `Routes`, `Screen` y `Texts` en `main` | Base de IA | Solo B7, B11 y F3 |
| La enmienda de la 0068 para acciones con segundo factor | Base de IA | Solo B11 |
| Aprobar los tableros `ARQ` | Ezequiel | Solo F1 en lo que cambia, F2 y F5 |

**Como mucho una migración abierta** de este desarrollo. La 1 lleva dos, en serie: la de B1 y después la de B5.

## Entrega 1 · Ver

Se cierra cuando un operador contesta las diez preguntas en la pantalla y en el Asistente, y nadie más puede.

### K1 · Contrato de la 1

Escribir en `docs/contracts/openapi.json` las cinco rutas de la 1 ([spec](spec.md#contrato)), con sus dos controllers en `Api/Controllers/Platform/` devolviendo 501. Los ejemplos incluyen un trabajo de cada estado, uno sin datos, uno de otra versión y una vista sin nada trabado. En el front, `npm run contracts` y los dobles en `src/test/mocks`. **Prueba:** `RouteIsolationMatrixTests` y `contracts:check`.

### Back

Rutas desde `src/ArquitecturaBaseMultitenant.`. (R) lleva revisión adversarial.

| Tarea | Qué hace y archivos | Copia de | Prueba dirigida |
|---|---|---|---|
| B1 · Permiso e historial (R) | `platform.jobs.read` en `Domain/Authorization/PlatformPermissions.cs` y sus textos. `Domain/Platform/ScheduledJobRun.cs`, su configuración, repositorio y `ScheduledJobRunService`: empezar, terminar, omitir y borrar lo de más de 90 días. Una migración con la tabla y el reparto del permiso. Su fila en el inventario de almacenamiento | La migración `PlatformOperatorIntegrationPermissions`. `LoginAuditRepository` para borrar por tandas | `ScheduledJobRunTests` nuevo: abre, cierra, omite y borra de a 500. `PlatformPermissionAssignmentTests`: lo recibe quien ve Auditoría o administra operadores, y nadie más. `StorageLocationTests` |
| B2 · Cada trabajo dice cómo terminó (R) | `IScheduledJob.RunAsync` devuelve `ScheduledJobResult`. `ScheduledJobDispatcher` anota y deja en rojo lo que tuvo fallas. `SkipWhenRunningAttribute` anota la omisión. `CleanupDrain` y `TenantJobRunner` devuelven fallas y pendientes en lugar de solo anotarlos, y cada `*Job.cs` los junta | `AssistantRetentionProgress`, que ya cuenta fallas, omitidos y corte por tiempo | TR-01 a TR-03 en `ScheduledJobClusterTests`. `CleanupDrainTests`. Un caso por trabajo en su propia prueba: una organización falla y las demás terminan |
| B3 · Funciones y textos | `WorkFunction` y `IWorkFunctionContributor` en Application. `QueuedMessageDefinition.Function` y, en `IScheduledJob`, `Function` y `Texts`. Un catálogo que valida al arrancar. Los textos de las 17 funciones y de cada trabajo, en los recursos de su módulo | `QueuedMessageCatalog` y `ReportDatasetDefinition.Texts` | `WorkFunctionCatalogTests` nuevo: ninguno sin función ni textos. `CoreTextsNeutralTests`, `ModuleIsolationTests` y `ModuleRemovalGuideTests` |
| B4 · Leer los trabajos | `PlatformScheduledJobsController`, `PlatformScheduledJobService` y dos lectores: el de corridas y `ScheduledJobCalendarReader`, que lee `hangfire.hash` y si el bloqueo está tomado con la conexión de EF | `PlatformAuditController` y `PlatformAuditService` | `PlatformScheduledJobTests` nuevo: TR-01, TR-04 y TR-06. La próxima vez, igual a `GetRecurringJobs()`. Tres consultas como mucho en `PlatformListQueryCountTests` |
| B5 · La función de lo trabado (R) | Migración con `messaging.read_stuck_work` e índices en `dispatch`, creados sin bloquear. Su línea en `StorageCrossings.txt` | `messaging.has_work_signal` y su índice, en `DispatchWorkSignalIndex` | `StuckWorkFunctionTests` nuevo: TR-05. `BackgroundSchemaGrantsTests`: `mt_app` sigue sin leer `dispatch`. Con 100.000 mensajes, plan por índice y menos de 500 ms |
| B6 · Leer lo trabado | `PlatformStuckWorkController`, `PlatformStuckWorkService` y `IWorkBacklogReader`, el puerto para la función que lee su dato propio: Archivos en el núcleo, Difusiones en WhatsApp y Avisos del tope en el Asistente. Los dos primeros cuentan con una función de PostgreSQL, porque sus tablas son de cada organización. `RabbitMqHealthCheck` expone lo esperado y lo activo de esta copia | `StoredFileCleanupReader`, `WhatsAppChannelReader` y `PlatformAuditService` | `PlatformStuckWorkTests` nuevo: TR-04 a TR-06, el orden, lo de más de 30 días y el tope de 1.000. Si falla una consulta, falla la vista |
| B7 · IA de la 1 | Registrar `PlatformJobReadSource`, `PlatformJobScreenSource` y `ScheduledJobRunDatasetSource`. Artículo `platform.jobs`, `CapabilityCoverage/jobs.tsv` y las preguntas 1 a 11 en `TestFeatures/ChannelQuestions/jobs` | Lo que deje Base de IA. `PlatformSecurityReadSource` | La batería de preguntas con el permiso y sin él. `CapabilityCoverageTests`. TR-04 por invocación directa con credencial de organización |

**Detalles que no se pueden perder**

- **B1.** `Number` es una secuencia de la base, y es el número que ve la persona. `Origin` admite «a pedido» desde ahora, aunque recién se escribe en la 2.
- **B2.** Anotar corre en su propio alcance y nunca frena el trabajo: si falla, va al log. El cierre por apagado usa un plazo de 5 segundos. Quien empieza una corrida cierra la que haya quedado abierta del mismo trabajo, porque tiene el bloqueo.
- **B2.** El filtro de Hangfire es síncrono. Anota la omisión con la misma conexión síncrona con que ya busca el bloqueo, por el servicio.
- **B2.** Los sobres que ya existen en Hangfire no cambian: `ScheduledJobDispatcher.RunAsync(id, ct)` conserva nombre y firma.
- **B4.** «En curso» es una corrida abierta con el bloqueo `scheduled-job:<id>` tomado en `pg_locks`. Abierta y sin bloqueo es «Falló, se cortó».
- **B4.** Demorada: la próxima vez ya pasó hace más de 10 minutos.
- **B5.** La función recibe los contratos que son señal. Una señal que falló no cuenta si otra posterior del mismo contrato y la misma organización terminó. En `trigger-broadcast` compara por difusión, que lee del cuerpo sin devolverla.
- **B5.** Plazos: sin salir, 2 minutos; sin que nadie la tome, 5 minutos desde que le tocaba; cortada, 2 minutos después de vencer su reserva. Son técnicos y van juntos en `StuckWorkPolicy`.
- **B5.** El índice de partida es `(origin, contract, inserted_at)`. Cuesta una entrada más por mensaje: medir el alta antes y después, y si pasa del 5 % probar uno de bloques.
- **B6.** Todo se lee en la misma transacción. No se atrapa la falla de una fuente para seguir: PostgreSQL ya la dejó abortada y la vista diría «al día».

### Front

| Tarea | Qué hace y archivos | Copia de | Prueba dirigida |
|---|---|---|---|
| F1 · Horarios | «Trabajos» en `src/layouts/navigation/platform.ts` y las rutas `/plataforma/trabajos`, `/plataforma/trabajos/:id` y `/plataforma/trabajos/trabados`. En `src/areas/platform/jobs`: la página con su selector de dos vistas, la lista, la ficha rápida y el historial. `platformJobs.json` en es y en | Tableros `JP1-Tareas` y `JP1-Historial` en «Solo consulta», y `ARQ-Horarios`. `SecurityAuditPage.tsx` y el `SegmentedControl` de Chats | `JobsPage.test.tsx`: cada palabra de estado, buscar, filtrar, volver al mismo lugar, sin permiso, sin datos y una entrada de menú que aparece solo con el permiso |
| F2 · Qué está trabado | La vista, el detalle de una función y el detalle técnico | `ARQ-Resumen` y `ARQ-Diagnostico`. `QuickDetail.tsx` y `DetailGrid.tsx` | `StuckWorkPage.test.tsx`: orden, «Con problemas» y «Todas», todo al día, error que no dice «al día», y 20 idas y vueltas sin pedidos en reposo |
| F3 · El ícono y los enlaces | `useAssistantContext` en la lista, la ficha y lo trabado, con sus preguntas sugeridas | Lo que deje Base de IA | Prueba de la página: manda la pantalla y el ID, nunca el nombre ni las filas |

### S1 · Comprobar y cerrar la 1

| Prueba | Qué tiene que dar |
|---|---|
| Dos copias, una de la versión anterior | La vieja corre sin anotar y se ve «Sin datos». La nueva no pierde ninguna corrida |
| 100.000 mensajes, 100 organizaciones y una con el 90 % | Hasta tres consultas por vista y menos de 500 ms |
| Diez minutos con la pantalla cerrada, y quieta | Cero consultas nuevas en `pg_stat_statements` |
| Quitar un módulo en una base vacía | Se van sus trabajos, funciones y textos. Lo demás sigue |
| E2E real y recorrido en los dos anchos | Las diez preguntas en la pantalla y en el Asistente |
| Galería en las cuatro marcas | Igual a los tableros aprobados |

**Texto para el chat de back**

> Leé la spec con sus tres partes y este plan. Contrastá «Qué verificar al arrancar» con `main` y anotá solo lo que cambió. Cerrá K1 y avisale al front. Después B1 a B6 en orden, cada una con su prueba y el build. B7, cuando Base de IA esté en `main`. No toques el front ni uses proveedores reales.

**Texto para el chat de front**

> Con K1 en `main`, hacé F1 y F2 con respuestas de prueba. Copiá los tableros aprobados. Mostrá solo lo que manda el servidor: los nombres, los motivos y las palabras no se escriben en el front, salvo las de estado. F3, cuando Base de IA esté en `main`.

## Entrega 2 · Cambiar 7, 8 y 14

**Dos publicaciones, en este orden.** B8 lee el horario guardado y nadie lo escribe todavía. Recién cuando todas las copias tienen B8 entra lo demás ([0060](../../../decisions/0060-dos-versiones-conviven.md)). En local alcanza con dos PR seguidos.

| Tarea | Qué hace y archivos | Copia de | Prueba dirigida |
|---|---|---|---|
| K2 · Contrato de la 2 | `next-runs`, `PUT` y `POST runs`, con sus errores y ejemplos | K1 | `RouteIsolationMatrixTests` |
| B8 · Leer lo guardado (R) | `ScheduledJobPolicy` con su tabla. `ScheduledJobCatalogSync` programa lo guardado y usa el horario del código solo si no hay nada. El despachador comprueba que le toca antes de correr, y si no, omite y corrige el horario | `ScheduledJobPolicy.AllowsExecution` de ArquitecturaBase, solo como referencia | TR-07 en `ScheduledJobClusterTests`: dos catálogos con horarios distintos, en los dos órdenes de arranque y apagado |
| B9 · Guardar (R) | `platform.jobs.manage` en `RequiringRecentProof`. Validar, comparar la versión, guardar, dejar el `SecurityEvent` y el mensaje que aplica el cambio, todo en una transacción. Las tres próximas veces, con la librería Cronos, la misma que usa Hangfire | `PlatformSettingsService` y `PlatformSettingsAuditWriter` | TR-07 y TR-08. Hora repetida, hora que no existe, semana sin días, dos operadores y la caída entre guardar y aplicar |
| B10 · Correr ahora (R) | `platform.jobs.run`. Guarda el pedido como una corrida «a pedido» y después de confirmar dispara el trabajo con su mismo ID. La corrida que empieza toma el pedido más viejo. Si ya hay una en curso, el pedido se une a ella | `DurableIdempotencyService` | TR-08: doble clic, respuesta perdida, coincidencia con la hora, apagado y permiso quitado entre pedir y correr |
| B11 · IA de la 2 | `platform_job_preview` y la acción `jobs.reschedule@1`, con `ConfirmIn = Screen`. Correr ahora sigue excluido, con su motivo | Lo que deje Base de IA | Preguntas 9 y 11. `AssistantActionDeclarationTests` |
| F4 · Editar, apagar y correr | Las pantallas aprobadas D58 a D64, con la advertencia de cada trabajo | `JP1-Horario`, `JP1-Manual`, `JP1-Desactivada`, `JP1-Ejecutar`, `JP1-Aceptada` y `JP1-Incierta`. `PlatformSettingsPage.tsx` | Borrador que sobrevive a un 409, guardar no corre, solo ver, solo cambiar, solo correr y respuesta perdida |
| S2 · Comprobar y cerrar la 2 | Dos copias y dos versiones, medir una pasada diaria y otra después de siete días apagado | S1 | TR-07 y TR-08 de punta a punta |

**Por qué hace falta el mensaje.** El calendario de Hangfire es uno solo para todas las copias, así que alcanza con que una lo aplique. El mensaje asegura que eso pase aunque la que guardó se caiga justo después.

**Enmienda que pide la 2,** a la [0076](../../../decisions/0076-mensajeria-y-trabajos-programados.md) §7, que dejó las acciones para «una decisión aparte»: «Cambiar un horario y correr un trabajo se hacen desde Trabajos, con su permiso, segundo factor, motivo y evento. `/ops/hangfire` sigue de solo lectura». Las ADR las escribe el chat Base de IA.

**Los demás, de a uno (B12).** Cada trabajo se habilita con su ficha cumplida: su fila de la [matriz](../../despliegue/10-contrato/plan.md#matriz-por-tarea), sus modos, su advertencia y su prueba. El 9 y el 10, separados. El 15, con altas y bajas que se recuperan solas. El 16, con pausa de hasta siete días. El 17 y el 19, con la capacidad medida. El 20, con intervalo de 1 a 24 horas, que no entra en un cron y pide su propio cálculo. Los plazos y sus simuladores son de Configuración y tienen un solo dueño.

### Horarios desde Plataforma

- **Frecuencia:** todos los días, o uno o varios días de la semana, a una hora y en una zona. Ejemplo: lunes y jueves a las 03:00 de Buenos Aires. Los intervalos, solo el trabajo que los admite.
- **Modos:** automático; a pedido, sin próxima vez; y apagado, que tampoco acepta «Correr ahora».
- **Antes de guardar** se ve cuándo correría. **Después,** la próxima vez que calculó el servidor. Guardar no corre nada.
- **Lo que se hace por evento no tiene horario.** Se dice qué lo dispara y dónde se cambia su plazo.

## Entrega 3 · Casos de una organización

| Tarea | Qué hace y archivos | Copia de | Prueba dirigida |
|---|---|---|---|
| K3 · Contrato de la 3 | Las tres rutas de [casos](spec-parte-casos.md#contrato) | K1 | `RouteIsolationMatrixTests` |
| B13 · Entrar con motivo (R) | `platform.jobs.inspect`, la consulta que vence y su `SecurityEvent` antes de entrar. La función de `dispatch` por organización | `PlatformActionGuard` y `messaging.can_rescue_file` | TR-09, con dos organizaciones |
| B14 · Los tres lectores | `IStuckWorkCaseReader` de Archivos en el núcleo, de Difusiones en WhatsApp y de Avisos del tope en el Asistente | `WhatsAppBroadcastSettlementWriter`, `AssistantBudgetNotifier` y `StoredFileCleanupService`, solo para leer los mismos datos | TR-09. Lote a medias, difusión frenada y aviso sin nadie que lo reciba. Módulo quitado |
| F5 · Organización, caso y envíos | Las tres pantallas | `ARQ-Colas`, `ARQ-Operacion` y `ARQ-Salidas` | Cambiar de organización pide otro motivo. Al volver, el mismo lugar. Permiso quitado |
| S3 · Comprobar y cerrar la 3 | Aislamiento con dos organizaciones y dos copias | S1 | TR-09 de punta a punta |

## Entrega 4 · Intervenir

Se planifica al terminar la 3, con casos reales a la vista. Primero se comprueba si la recuperación a mano sigue haciendo falta.

| Tarea | Qué hace | Prueba dirigida |
|---|---|---|
| B15 · Tomar y conciliar (R) | [Órdenes con vista previa](spec-parte-casos.md#intervenir-entrega-4), versión y evidencia | Dos operadores, vista previa vencida y permiso quitado |
| B16 · Recuperar un archivo (R) | Volver a pedir el borrado de uno liberado | TR-10 |
| F6 · Revisar y confirmar | `ARQ-Revisar` y `ARQ-Confirmar`, puestas al día y aprobadas | Doble clic, nada para recuperar y resultado a medias |

## Verificación de la etapa

| Caso | Tareas responsables |
|---|---|
| [TR-01](spec.md#aceptación-de-contrato) | B1, B2, B4, F1 y S1 |
| [TR-02](spec.md#aceptación-de-contrato) | B2 y F1 |
| [TR-03](spec.md#aceptación-de-contrato) | B2, B4 y S1 |
| [TR-04](spec.md#aceptación-de-contrato) | K1, B4, B6, B7, F1 y F2 |
| [TR-05](spec.md#aceptación-de-contrato) | B5, B6 y F2 |
| [TR-06](spec.md#aceptación-de-contrato) | B3, B4, B6 y S1 |
| [TR-07](spec.md#aceptación-de-contrato) | B8, B9, F4 y S2 |
| [TR-08](spec.md#aceptación-de-contrato) | B9, B10, F4 y S2 |
| [TR-09](spec-parte-casos.md#aceptación-de-contrato) | B13, B14, F5 y S3 |
| [TR-10](spec-parte-casos.md#aceptación-de-contrato) | B16 y F6 |

### Documentos de cada entrega

- **Ficha** `docs/features/plataforma-trabajos.md`, con la matriz vigente, «Carpetas» y «Lo verifica». La de Auditoría suma los eventos nuevos en la 2.
- **Manual** `docs/manual/plataforma/trabajos.mdx`, con «Para probar» y capturas reales, y su caso en `docs/manual/pruebas/plataforma.mdx`.
- **Técnica:** [Hangfire](../../../architecture/hangfire.md) y [salud y operación](../../../despliegue/salud-y-ops.md) mandan primero al panel, y la regla de [trabajos de fondo](../../../rules/trabajos-de-fondo.md) suma que cada trabajo devuelve cómo terminó y declara su función. Los plazos técnicos nuevos van a [lo que se queda en archivos](../../../despliegue/en-pantalla.md#lo-que-se-queda-en-archivos-y-por-qué).
- **En destino,** con la etapa 10: dos revisiones activas y un relevo.

### Riesgos y cómo se cuidan

| Riesgo | Qué lo cuida |
|---|---|
| Datos personales | La 1 no guarda ni muestra ninguno. En la 2, quién hizo qué queda solo en Auditoría. En la 3, referencias sin nombre ni teléfono |
| Dos versiones | Tablas y función aditivas. Se lee antes de escribir. Volver atrás deja la tabla sin uso, sin borrar nada |
| Volumen | 37 corridas por día y 90 días. Lo trabado se cuenta con índice y con tope |
| Un trabajo deja de correr por anotar | Anotar nunca frena. Lo prueba B2 con la tabla bloqueada |
| Decir «al día» sin saberlo | «Sin datos» y error entero. Lo prueban TR-02, TR-05 y F2 |

## Criterio para revisar los demás jobs

Revisar cada responsabilidad por separado según [trabajos de fondo](../../../rules/trabajos-de-fondo.md): qué la origina, cuándo debe ocurrir, qué la invalida y cómo se recupera.

| Cuándo hay trabajo | Mecanismo | Ejemplo |
|---|---|---|
| Un cambio exige actuar ahora | Encolar en la transacción y entregar por RabbitMQ al confirmar | Despertar el envío de los mensajes del Outbox |
| Un evento fija un vencimiento o un reintento | Encolar un mensaje diferido con identidad y fecha en la misma transacción. Revalidar al recibir | Ejecutar una baja al terminar su gracia |
| El calendario exige mantenimiento por lotes o una conciliación indispensable | Mantener Hangfire con exclusión entre copias y justificar la frecuencia | Limpiar cada día los envíos terminados |

Si un trabajo mezcla responsabilidades, separar las que pueden dispararse por evento. Un barrido no se retira sin equivalencia, conciliación de lo pendiente, recuperación, convivencia de dos versiones y reversión sin repetir efectos. Mientras siga activo, una prueba que lo ejecuta no demuestra el relevo: las pruebas de corte corren con el barrido apagado. El cierre de los 20 lo lleva el punto 7.

### Jobs

Cada ficha tiene su decisión, sus defectos y sus pruebas. El 4 y el 5 comparten la suya.

| Job | Ficha |
|---|---|
| 1 · Retención del Outbox | [job-01](job-01-retencion-del-outbox.md) |
| 2 · Bajas y retenciones | [job-02](job-02-bajas-y-retenciones-por-rabbitmq.md) |
| 3 · Retención de identidad | [job-03](job-03-retencion-de-identidad.md) |
| 4 y 5 · Invitaciones vencidas y su limpieza | [job-04](job-04-auditoria-de-invitaciones-vencidas.md) |
| 6 · Lecturas de la campana | [job-06](job-06-lecturas-de-la-campana.md) |
| 7 · Contadores vencidos | [job-07](job-07-limpieza-de-contadores-vencidos.md) |
| 8 · Claves de idempotencia | [job-08](job-08-limpieza-de-claves-de-idempotencia.md) |
| 9 · Archivos | [job-09](job-09-archivos.md) |
| 10 · Integraciones | [job-10](job-10-integraciones.md) |
| 11 · Chats esperando | [job-11](job-11-chats-esperando.md) |
| 12 · Difusiones de WhatsApp | [job-12](job-12-difusiones-de-whatsapp.md) |
| 13 · Retiro de formularios en WhatsApp | [job-13](job-13-retiro-de-formularios-en-whatsapp.md) |
| 14 · Sesiones de formularios de WhatsApp | [job-14](job-14-limpieza-de-sesiones-de-formularios-de-whatsapp.md) |
| 15 · Plantillas de WhatsApp | [job-15](job-15-sincronizacion-de-plantillas-de-whatsapp.md) |
| 16 · Mensajes de WhatsApp | [job-16](job-16-retencion-de-mensajes-de-whatsapp.md) |
| 17 · Documentos de Formularios | [job-17](job-17-documentos-de-formularios.md) |
| 18 · Avisos de presupuesto del Asistente | [job-18](job-18-avisos-de-presupuesto-del-asistente.md) |
| 19 · Retención del Asistente | [job-19](job-19-retencion-del-asistente.md) |
| 20 · Copias temporales del Asistente | [job-20](job-20-copias-temporales-del-asistente.md) |
| Historial de RabbitMQ, sin programar | [retención del transporte](retencion-del-transporte.md) |

## Cambios al contrato
