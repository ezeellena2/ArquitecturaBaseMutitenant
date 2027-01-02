# Trabajos de Plataforma

**Revisado:** 2027-01-02

Un operador puede averiguar cuándo se ejecutó una limpieza y qué función tiene pedidos demorados, cambiar el horario de los trabajos que lo admiten, ejecutarlos, y ver o intervenir en lo trabado de una organización por vez. [Manual](../manual/plataforma/trabajos.mdx) · [Catálogo y alta de otra área](../plans/trabajos-de-fondo/10-tareas-de-plataforma/spec-parte-catalogo.md) · [Contrato y datos](../plans/trabajos-de-fondo/10-tareas-de-plataforma/spec-parte-contrato.md).

## Operaciones y canales

Las cinco consultas requieren `access=platform` y el permiso vigente `platform.jobs.read`. Se autorizan en cada pedido, incluso al pasar de la lista a una ficha. El permiso se entregó por única vez a quienes leían Auditoría o administraban operadores. Una revocación posterior se respeta aunque se reaplique la migración.

| Consulta en la web | Ruta GET bajo `/api/platform/` | Qué se ve |
|---|---|---|
| Horarios | `scheduled-jobs` | Trabajos instalados, última ejecución, próximo turno y estado |
| Ficha | `scheduled-jobs/{id}` | Qué hace, a qué función pertenece y qué revisar |
| Historial | `scheduled-jobs/runs` | Diez ejecuciones por página, por trabajo, número o atención |
| Qué está trabado | `stuck-work` | Totales y antigüedad por función, incluidos los pendientes que se detectan fuera de la cola |
| Detalle técnico | `stuck-work/technical` | Contratos, colas y escuchas de la copia consultada |

Son consultas sin confirmación. Inicio muestra el pendiente prioritario en **Para resolver**. Lo que agotó sus intentos se ve acá como **Falló**: la cola no crea un incidente de Soporte. Una función ausente de esta versión puede aportar mensajes a **Otros**. Nunca se entregan nombres de organizaciones, destinatarios ni cuerpos de mensajes.

El Asistente de Plataforma consulta los mismos servicios desde Inicio o el ícono. Usa `platform_jobs` para los horarios, `platform_job` para la ficha y sus diez ejecuciones más recientes, `platform_stuck_work` para las funciones y `platform_queues` para las colas. La ayuda `platform.jobs` y cada pantalla exigen el mismo permiso. Con la ficha abierta vuelve a leer el trabajo elegido por su identificador. La revocación impide consultar y entregar. WhatsApp y MCP todavía no admiten operadores. El reporte de ejecuciones queda en B11. [Matriz de canales](../plans/trabajos-de-fondo/10-tareas-de-plataforma/spec-parte-canales.md).

### Cambios e intervenciones

Cada permiso es individual, incluye **Ver trabajos** y se dio por única vez a quien administra operadores. Salvo consultar casos, todos piden un segundo factor reciente. Cada acción deja su evento con el motivo en la misma transacción.

| Operación | Ruta bajo `/api/platform/` | Permiso | Evento |
|---|---|---|---|
| Ver los próximos turnos de un horario sin guardar | `GET scheduled-jobs/{id}/next-runs` | `platform.jobs.read` | — |
| Cambiar el horario, pausar o apagar | `PUT scheduled-jobs/{id}` | `platform.jobs.manage` | `ScheduledJobChanged` |
| Ejecutar ahora | `POST scheduled-jobs/{id}/runs` | `platform.jobs.run` | `ScheduledJobRunRequested` |
| Abrir los casos de una organización o de Plataforma | `POST stuck-work/scopes` | `platform.jobs.inspect` | `PlatformTenantEntered` o `PlatformWorkInspected` |
| Leer los casos | `GET stuck-work/cases` y `cases/{caseRef}` | `platform.jobs.inspect` | el de la apertura |
| Tomar, cerrar o conciliar | `POST …/take`, `…/release`, `…/reconcile` | `platform.jobs.review` | `WorkCaseTaken`, `WorkCaseReleased`, `WorkCaseReconciled` |
| Volver a pedir un borrado | `GET` y `POST …/recovery` | `platform.jobs.recover` | `WorkCaseRecovered` |

**Canales.** El Asistente de Plataforma calcula los turnos de un horario (`platform_job_preview`), dice el modo y las advertencias de cada trabajo y prepara un cambio de horario (`jobs.reschedule@1`), que abre la ficha completado y sin motivo. No guarda, no ejecuta y no lee casos: el motivo escrito, el segundo factor y el evento previo a la lectura van en la web. WhatsApp y MCP no admiten operadores. El reporte `job_runs` sigue pendiente en B11.

**Horarios.** Se pueden cambiar `rate-limit.counter-cleanup` (automático, manual o apagado), `idempotency.cleanup` y `whatsapp.flow-session-cleanup` (automático o en pausa, hasta siete días desde que empezó). Los demás responden 422. Lo guardado manda sobre el código: `ScheduledJobCatalogSync` lo aplica al arrancar y con el mensaje `platform.apply-scheduled-jobs`. Al empezar una vuelta, `ScheduledJobRunService` mira si le toca. Si no, queda **Omitida** con su motivo y el calendario se corrige. Un pedido a mano vence a los diez minutos y vuelve a mirar el permiso de quien lo hizo. Dos pedidos antes de empezar son una sola corrida.

**Casos.** La referencia de la consulta va firmada en `X-Case-Scope`, dura 15 minutos y es de quien la abrió. Vencida, ajena o inventada da el mismo 404. Nunca se muestran teléfonos, nombres, plantillas, montos ni archivos. Archivos, Difusiones y Avisos del tope leen su dato propio. Las demás funciones muestran lo que dice la cola. Un turno del Asistente y una publicación, que viajan sin organización, aparecen en la de su dueño.

**Intervenir.** Tomar un caso solo avisa quién lo mira. Conciliar anota qué se comprobó de un resultado dudoso y no envía nada: el resumen deja de contarlo. Recuperar vuelve a pedir el borrado de los archivos de un lote que siguen liberados, nunca de uno en uso, y exige una vista previa de cinco minutos que deja de valer si algo cambió. No se puede pausar una cola, ver un mensaje ni reenviar.

## Alcance de los resultados

- La ficha distingue las fallas de las ejecuciones parciales de los últimos 30 días. El motivo de la demora corresponde al turno actual, aunque la ejecución anterior haya terminado bien.
- En **Qué está trabado**, los pedidos que llevan más de 30 días trabados se cuentan al pie. No se suman a las filas actuales.
- **Correos y mensajes** cuenta también los envíos cerrados por una falla del servicio en las últimas 24 horas. Quedan afuera los rechazos por el destinatario y los correos que no se sabe si llegaron.
- Las preguntas en Plataforma se hacen por escrito. Las preguntas por voz quedan para la Base de IA.

## Carpetas

- `Api/Controllers/Platform/` y `Application/Services/Platform/` alojan las rutas y la política común de estado, orden y atención.
- `Infrastructure/Scheduling/` registra las ejecuciones y traduce el horario guardado a Hangfire. Un módulo suma los casos de su función con un `IStuckWorkCaseReader`. `Infrastructure/Persistence/Readers/` y los lectores de cada módulo aportan las mediciones. Si una fuente falla, la consulta falla para evitar que parezca que está todo al día.
- En el front, `src/areas/platform/jobs/` muestra las dos vistas. Los grupos de Inicio se calculan por separado. El horario usa la zona de la cuenta.

## Lo verifica

`PlatformJobScheduleTests` y `ScheduledJobPolicyTests` cubren el horario guardado, las pausas, los cambios de hora, el permiso quitado y los pedidos repetidos o vencidos. `PlatformJobActionSourceTests` cubre lo que prepara el Asistente. `PlatformWorkCaseTests` cruza dos organizaciones, dos operadores y un lote con un archivo en uso. En el front, `JobControls.test.tsx` y `WorkCasesPage.test.tsx`. `ScheduledJobRunTests`, `ScheduledJobClusterTests` y `PlatformOperatorJobsUpgradeTests` cubren la ejecución, las superposiciones y el reparto. `WorkFunctionCatalogTests`, `PlatformScheduledJobTests`, `WorkSummaryBuilderTests`, `StuckWorkFunctionTests`, `PlatformStuckWorkTests` y `RouteIsolationMatrixTests` comprueban catálogo, lecturas y permisos. `CapabilityDeclarationTests` valida pantallas, rutas y canales. La batería de `TestFeatures/ChannelQuestions/jobs/` comprueba las preguntas de consulta, el contexto y la pérdida del permiso entre lectura y respuesta. `McpHelpTests` controla que una credencial de organización no vea la ayuda ni las consultas de Plataforma. En el front, `JobsPage.test.tsx` y `StuckWorkPage.test.tsx` ejercitan los recorridos.
