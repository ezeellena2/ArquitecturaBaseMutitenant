# N2 · Recordatorios y demoras

**Estado:** pendiente · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [Recordatorios y demoras](spec.md)

**Al terminar:** «recordame mañana a las 9» y «avisame si una aprobación se demora dos horas» andan desde la pantalla, el Asistente y WhatsApp. **A** (recordatorios) y **B** (demoras) son dos entregas, con su PR cada una, y van a la par en dos chats: cada una tiene su turno. La que entra segunda rehace su migración de la cola.

## Contrato

### K0 · Mirar antes de tocar

Contrastar con `main`: N1 en uso, `Self` y el botón de la base de IA, quién tiene abierta `PlatformSettings` y qué pide Módulos para declarar uno nuevo. Buscar la última migración que reescribió `messaging.route_message` y `messaging.hold_turn`, y ver si hay otra abierta que las toque.

### K1 · Lo que comparten back y front

Los modelos, las rutas y sus tipos, en un contrato por entrega. La acción que se confirma con botón se declara con su texto y con dónde llega el aviso.

| Caso | Tareas |
|---|---|
| [AV-02A · Un recordatorio, un aviso](spec.md#aceptación-de-contrato) | B1–B4, F1–F2 |
| [AV-02B · La demora se corta](spec.md#aceptación-de-contrato) | B9–B10, F4 |
| [AV-02C · De quién es la regla](spec.md#aceptación-de-contrato) | B7–B8, B10–B11, F5 |
| [AV-02D · «Avisame si se demora dos horas»](spec.md#aceptación-de-contrato) | B8, B12, F6–F7 |
| [AV-02E · Sin módulo no se rompe nada](spec.md#aceptación-de-contrato) | B4, B6, B13 |
| [AV-02F · Automatizaciones no abre Formularios](spec.md#aceptación-de-contrato) | B7, B11–B12, F4 |

## Back

**A · Recordatorios**

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| B1 · El recordatorio | N1, K1 | `Domain/Notifications/NoticeReminder.cs`, con `Attempts` y `NextAttemptAtUtc`, su configuración y la migración `NoticeReminders`: la tabla, `Outcome` en `NoticeEntries` y la función que dice en qué organizaciones hay. En `ITimeZoneService`, una operación que corre la hora que no existe y lo dice: la de hoy lanza una excepción | `WhatsAppBroadcast` (`ScheduleRevision`) y `TimeZoneService.ConvertBoundaryToUtc` | `NoticeReminderTests`: lunes, martes, lunes. `TimeZoneServiceTests`: hora que no existe y hora repetida |
| B2 · El turno | B1 | `notifications.run-due` en la cola `work`, con `NoticeReminder` como su fila; `NoticeDueService.cs`, su `IOrganizationTurnWork`, que nunca agenda a más de un día; `NoticeDueSafetyNetParticipant.cs`; la migración `NoticeDueTurn`, que parte de las funciones vigentes y suma a `hold_turn` la operación de reponer; `recuperar-colas.sql` | `FormActionTurnWriter.cs`, `WhatsAppFlowRetirementSafetyNetParticipant.cs` y `AssistantBudgetRecheckRouteMigrationTests.cs` | `NoticeDueTurnTests`: el más próximo reemplaza al agendado; uno a 30 días con la cola borrada **y la marca viva;** dos copias; mil vencidos de una organización no frenan a otra. `QueuedMessageFairnessArchitectureTests` |
| B3 · Guardar y avisar | B2 | `NoticeReminderService.cs`; `INoticeSubjectSource`, con su parte en Formularios, que dice quién ve el caso y en qué quedó | `NoticeHistoryWriter.cs` | `NoticeReminderDueTests`: las cuatro filas de la tabla de la spec, organización suspendida y RabbitMQ caído al guardar |
| B4 · Rutas, topes y limpieza | B3 | `NoticeRemindersController.cs` con su cursor; sus dos topes, con el método y el validador que dejó el plazo del historial; fin de membresía, `notifications.read-cleanup`, `PersonalDataPurgeTests` y cruces | `NoticeEntriesController.cs` | `NoticeReminderEndpointTests`: tope, conflicto y ajeno. Bajar un tope no borra lo que ya está |
| B5 · Los canales | B3, y `Self` y el botón de la base de IA | `NoticeActionSource.cs`, `NoticeActionWriter.cs`, que deja el recibo de cada una con `BindReceipt`, y las lecturas, con `id` y `version` | `RoleActionSource.cs` | preguntas 6 y 7. Dos toques guardan una vez y el segundo dice «Eso ya está hecho». Con una credencial, no existe |

**B · Demoras**

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| B6 · El módulo | N1, K1 | `Domain/Automations/` y `Modules/Automations/` en Application, Infrastructure, Api y pruebas, cada una con su `AGENTS.md`, su `CLAUDE.md` y su fila en [el mapa](../../../../architecture/arbol.md); `automations` en el catálogo de módulos; los permisos con sus textos y su siembra en los roles que hoy administran Formularios; `AutomationsModuleLimitContributor.cs` con `AutomationPlatformSettings`; su palabra en `CoreTextsNeutralTests`, su lugar en `PendingGuides` hasta B13 y en `scripts/tocado/destinos.mjs`; migración `Automations` | el módulo Integraciones, `FormsModuleLimitContributor.cs` y `PlatformFormSettingsController.cs` | prender y apagar por organización, y las pruebas de módulos: `ModuleIsolationTests`, `ModuleControllersTests` y `ModuleLimitArchitectureTests` |
| B7 · Las reglas de la organización | B6 | `AutomationRule.cs`, `AutomationRuleService.cs`, su `Editor` y `AutomationRulesController.cs` | `FormRuleService.cs`, que ya pide `formrecords.read` | `AutomationRuleTests`: duplicada, borrador, activar, pausar y autor que se va |
| B8 · Las reglas propias | B7 | `AutomationDelayAlert.cs`, su servicio y su controlador. Los formularios que ve cada uno salen de sus roles en las reglas vigentes, por `IWaitingEpisodeSource`, y no de la cola abierta | `NoticeReminderService.cs` y `FormActionRoleGuard.cs` | `AutomationDelayAlertTests`: formulario de otro rol, sin nada esperando, tope, en pausa y reanudada, permiso perdido, y fin de membresía con treinta esperas |
| B9 · Abrir y cerrar esperas | B7 | `IWaitingEpisodeObserver` e `IWaitingEpisodeSource` en el núcleo; en Formularios, `FormApprovalNoticeIssuer.cs`, al que ya llaman pedir, decidir, corregir y anular | `WhatsAppWaitingNoticeTriggerIssuer.cs` | `AutomationWaitTests`: la decisión y el vencimiento a la vez, en los dos órdenes |
| B10 · Avisar | B8–B9 | `automations.run-due`, con sus dos tablas de esperas; su reposición y su migración de la cola; una operación en `INoticeHistoryWriter` que renueva un aviso y lo deja sin leer; `AutomationNoticeReasons`; lo que pasa con el módulo apagado: el turno que llega pausa y cancela, y `AutomationModuleActivationObserver.cs` deja un mensaje que pausa el resto; `AutomationCleanupJob.cs` | el turno de A, y `WhatsAppModuleActivationObserver.cs`, que también solo deja mensajes | `AutomationDueTests`: mil esperas de una organización no frenan a otra; corte a la mitad sin repetir; dos reglas, un aviso; prueba vencida y extendida; apagar y prender sin nada esperando |
| B11 · A quién y qué se muestra | B10 | el lector de quienes tienen el rol y ven el formulario; el permiso del área en reglas, Agenda, prueba y reporte | `FormActionRoleGuard.cs` | `AutomationRecipientTests`: rol vacío, quien la cargó y dos reglas juntas. `AutomationVisibilityTests`: AV-02F, y nada propio en ninguna vista de la organización |
| B12 · Los canales | B8, B11 | lecturas, acciones, el escritor y el reporte `automation_waits`; `CapabilityCoverage/automations.tsv` | `FormCatalogMcpWriter.cs` | preguntas 8 a 10. Activar por MCP no existe |
| B13 · Sacarlo | B12 | `docs/guides/quitar-automatizaciones.md`, y salir de `PendingGuides` | `quitar-formularios.md` | `ModuleRemovalGuideTests`, y el retiro con la base vacía: build, pruebas e ingreso |

## Front

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| F1 · A · Mis recordatorios | K1 | `layouts/notifications/RemindersPage.tsx`, con el botón en Avisos | `AuditPage.tsx` | cumplido mientras se edita, y vacío |
| F2 · A · El diálogo | F1 | `ReminderDialog.tsx`, desde un aviso y desde la solicitud | — | hora pasada, cambio de horario, doble toque |
| F3 · Los topes | K1 | A: dos campos en `areas/platform/settings/`. B: `platformSettings` en `modules/automations/registration.ts` | el plazo del historial, y `PlatformSettingsPart` de WhatsApp | mínimo, máximo y conflicto |
| F4 · B · Reglas y agenda | K1 | `src/modules/automations/`, con su `AGENTS.md` y su `CLAUDE.md`, sus textos y su entrada en Administración | `FormRulesPage.tsx` | pausar dice qué cancela; sin permiso de Formularios, la entrada no está |
| F5 · B · La regla de un rol | F4 | `AutomationRulePage.tsx` y «Probar sin enviar» | `FormRulesPage.tsx` | rol sin nadie; duplicada; borrador y activa a la vez |
| F6 · B · Avisarme si se demora | F1 | `DelayAlertDialog.tsx` en el módulo, y el grupo «Si algo se demora» que aporta a Mis recordatorios por su registro | `userDetailTabs`, con el que Formularios se suma a la ficha de una persona | sin módulo, o sin ver ningún formulario, el grupo no está; una igual no se repite; cambiarla, el tope, reanudarla y quitarla |
| F7 · Botón y pantalla desde el chat | B5, B12 | los adaptadores en `assistantActions.ts` de cada carpeta | `roles/assistantActions.ts` | la tarjeta muestra todo lo que se guarda y dónde llega |

## Verificación

E2E y recorrido a 1440 y 390 con reloj controlado. A: crear desde un aviso, moverlo, ver que llega uno. B: regla propia por WhatsApp simulado, regla de rol desde borrador, una solicitud que se demora y otra que se decide a tiempo. Borrar la cola con algo pendiente y reiniciar. Apagar el módulo y repetir A.

**Manual,** con su «Para probar» y sus capturas: [avisos](../../../../manual/identidad/avisos.mdx) con los recordatorios; una página nueva de Automatizaciones y la de [módulos](../../../../manual/plataforma/modulos.mdx) y [configuración](../../../../manual/plataforma/configuracion.mdx) de Plataforma. La ficha del módulo, `docs/features/automatizaciones.md`, y las de [MCP](../../../../features/mcp.md) y [reportes](../../../../features/reportes.md).

## Relación con otras etapas

- **Usa:** [N1](../n01-bandeja/plan.md). Las acciones, además, E3 de la base común de IA.
- **Deja:** reglas, esperas y módulo a [N4](../n04-politicas/plan.md) y [N8](../n08-secuencias/plan.md); algo para mandar, y cómo agendar, a [N3](../n03-correo/plan.md).

## Cambios al contrato

Vacía.
