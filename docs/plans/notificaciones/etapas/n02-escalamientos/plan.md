# N2 · Recordatorios y demoras

**Estado:** pendiente · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [Recordatorios y demoras](spec.md)

**Al terminar:** «recordame mañana a las 9» y «avisame si una aprobación se demora dos horas» andan desde la pantalla, el Asistente y WhatsApp. **A** (recordatorios) y **B** (demoras) son dos entregas. Arrancan con el despertador (B1), que es de A; después van a la par en dos chats.

## Contrato

### K0 · Mirar antes de tocar

Contrastar con `main`: N1 en uso, `Self` y el botón de la base de IA, quién tiene abierta `PlatformSettings` y qué pide Módulos para declarar uno nuevo. Buscar la última migración que reescribió `messaging.route_message` y `messaging.hold_turn`, y ver si hay otra abierta que las toque.

### K1 · Lo que comparten back y front

Los modelos, las rutas y sus tipos, en un contrato por entrega. La acción que se confirma con botón se declara con su texto y con dónde llega el aviso.

| Caso | Tareas |
|---|---|
| [AV-02A · Un recordatorio, un aviso](spec.md#aceptación-de-contrato) | B1–B4, F1–F2 |
| [AV-02B · La demora se corta](spec.md#aceptación-de-contrato) | B9–B10, F4 |
| [AV-02C · De quién es la regla](spec.md#aceptación-de-contrato) | B7–B8, B11, F5 |
| [AV-02D · «Avisame si se demora dos horas»](spec.md#aceptación-de-contrato) | B8, B12, F6–F7 |
| [AV-02E · Sin módulo no se rompe nada](spec.md#aceptación-de-contrato) | B4, B6, B13 |
| [AV-02F · Automatizaciones no abre Formularios](spec.md#aceptación-de-contrato) | B11–B12, F4 |

## Back

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| B1 · A · El despertador | N1, K1 | `INoticeDueSource`; el turno `notifications.run-due` y su consumidor; `NoticeDueSafetyNetParticipant.cs`; la migración `NoticeDueTurn`, que parte de las funciones vigentes de la cola; `recuperar-colas.sql` | `FormActionTurnWriter.cs`, `WhatsAppFlowRetirementSafetyNetParticipant.cs` y `AssistantBudgetRecheckRouteMigrationTests.cs` | `NoticeDueTurnTests`: el más próximo reemplaza al agendado, cola borrada con algo a 30 días, dos copias, y mil vencidos de una organización no frenan a otra |
| B2 · A · El recordatorio | K1 | `Domain/Notifications/NoticeReminder.cs`, su configuración y la migración `NoticeReminders` | `WhatsAppBroadcast` (`ScheduleRevision`) | `NoticeReminderTests`: lunes, martes, lunes; hora que no existe y hora repetida |
| B3 · A · Guardar y avisar | B1–B2 | `NoticeReminderService.cs`; `INoticeSubjectSource`, con su parte en Formularios, que dice también en qué quedó | `NoticeHistoryWriter.cs` | `NoticeReminderDueTests`: ya resuelta, permiso perdido, organización suspendida y RabbitMQ caído al guardar |
| B4 · A · Rutas, topes y limpieza | B3 | `NoticeRemindersController.cs`, sus dos topes en `PlatformSettings`, fin de membresía, retención y cruces | `NoticeEntriesController.cs`, y el plazo del historial para los topes | `NoticeReminderEndpointTests`: tope, conflicto y ajeno. Bajar un tope no borra lo que ya está |
| B5 · A · Los canales | B3, y el requisito propio de la base de IA | `NoticeActionSource.cs`, `NoticeActionWriter.cs` y las lecturas | `RoleActionSource.cs` | preguntas 6 y 7. Con una credencial, no existe |
| B6 · B · El módulo | N1, K1 | `Domain/Automations/` y `Modules/Automations/` en Application, Infrastructure y Api, cada una con su `AGENTS.md`, su `CLAUDE.md` y su fila en [el mapa](../../../../architecture/arbol.md); `automations` en el catálogo de módulos; los permisos con sus textos y su siembra en los roles que hoy administran Formularios; `AutomationsModuleLimitContributor.cs` con `AutomationPlatformSettings`; su palabra en `CoreTextsNeutralTests` y su lugar en `PendingGuides` hasta B13; migración `Automations` | el módulo Integraciones, `FormsModuleLimitContributor.cs` y `PlatformFormSettingsController.cs` | prender y apagar por organización, y las pruebas de módulos: `ModuleIsolationTests`, `ModuleControllersTests` y `ModuleLimitArchitectureTests` |
| B7 · B · Las reglas de la organización | B6 | `AutomationRule.cs`, `AutomationRuleService.cs`, su `Editor` y `AutomationRulesController.cs` | `FormRuleService.cs` | `AutomationRuleTests`: duplicada, borrador, activar, pausar y autor que se va |
| B8 · B · Las reglas propias | B7 | `AutomationDelayAlert.cs`, su servicio y su controlador; los formularios que ve cada uno, con `FormApprovalQueryFilters.cs` | `NoticeReminderService.cs` | `AutomationDelayAlertTests`: formulario de otro rol, tope, en pausa y reanudada, permiso perdido, y fin de membresía con treinta esperas |
| B9 · B · Abrir y cerrar esperas | B6 | `IWaitingEpisodeObserver` e `IWaitingEpisodeSource` en el núcleo; en Formularios, `FormApprovalNoticeIssuer.cs`, al que ya llaman pedir, decidir, corregir y anular | `WhatsAppWaitingNoticeTriggerIssuer.cs` | `AutomationWaitTests`: la decisión y el vencimiento a la vez, en los dos órdenes |
| B10 · B · Avisar | B1, B8–B9 | su `INoticeDueSource`, que escribe con `INoticeHistoryWriter`; el texto, que arma el sistema | `NoticeReminderService.cs` | `AutomationDueTests`: mil esperas de una organización no frenan a otra; corte a la mitad sin repetir; dos reglas, un aviso |
| B11 · B · A quién y qué se muestra | B10 | el lector de quienes tienen el rol y pueden ver la solicitud; el permiso del área en Agenda, prueba y reporte | `FormActionRoleGuard.cs` y `FormRuleService.cs`, que ya pide `formrecords.read` | `AutomationRecipientTests`: rol vacío, quien la cargó y dos reglas juntas. `AutomationVisibilityTests`: AV-02F, y nada propio en ninguna vista de la organización |
| B12 · B · Los canales | B8, B11 | lecturas, acciones, el escritor y el reporte `automation_waits` | `FormCatalogMcpWriter.cs` | preguntas 8 a 10. Activar por MCP no existe |
| B13 · B · Sacarlo | B12 | `docs/guides/quitar-automatizaciones.md`, y salir de `PendingGuides` | `quitar-formularios.md` | `ModuleRemovalGuideTests`, y el retiro con la base vacía: build, pruebas e ingreso |

## Front

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| F1 · A · Mis recordatorios | K1 | `layouts/notifications/RemindersPage.tsx`, con el botón en Avisos | `AuditPage.tsx` | cumplido mientras se edita, y vacío |
| F2 · A · El diálogo | F1 | `ReminderDialog.tsx`, desde un aviso y desde la solicitud | — | hora pasada, cambio de horario, doble toque |
| F3 · Los topes | K1 | A: dos campos en `areas/platform/settings/`. B: `platformSettings` en `modules/automations/registration.ts` | el plazo del historial, y `PlatformSettingsPart` de WhatsApp | mínimo, máximo y conflicto |
| F4 · B · Reglas y agenda | K1 | `src/modules/automations/`, con su `AGENTS.md` y su `CLAUDE.md`, sus textos y su entrada en Administración | `FormRulesPage.tsx` | pausar dice qué cancela; sin permiso de Formularios no aparece la solicitud |
| F5 · B · La regla de un rol | F4 | `AutomationRulePage.tsx` y «Probar sin enviar» | `FormRulesPage.tsx` | rol sin nadie; duplicada; borrador y activa a la vez |
| F6 · B · Avisarme si se demora | F1, tablero aprobado | `DelayAlertDialog.tsx` en el módulo, y el grupo «Si algo se demora» que aporta a Mis recordatorios por su registro | `userDetailTabs`, con el que Formularios se suma a la ficha de una persona | sin módulo el grupo no está; una igual no se repite; en pausa, reanudarla y quitarla |
| F7 · Botón y pantalla desde el chat | B5, B12 | los adaptadores en `assistantActions.ts` de cada carpeta | `roles/assistantActions.ts` | la tarjeta muestra todo lo que se guarda y dónde llega |

## Verificación

E2E y recorrido a 1440 y 390 con reloj controlado. A: crear desde un aviso, moverlo, ver que llega uno. B: regla propia por WhatsApp simulado, regla de rol desde borrador, una solicitud que se demora y otra que se decide a tiempo. Borrar la cola con algo pendiente y reiniciar. Apagar el módulo y repetir A.

**Manual,** con su «Para probar» y sus capturas: [avisos](../../../../manual/identidad/avisos.mdx) con los recordatorios; una página nueva de Automatizaciones y la de [módulos](../../../../manual/plataforma/modulos.mdx) y [configuración](../../../../manual/plataforma/configuracion.mdx) de Plataforma. La ficha del módulo, `docs/features/automatizaciones.md`.

## Relación con otras etapas

- **Usa:** [N1](../n01-bandeja/plan.md). Las acciones, además, E3 de la base común de IA.
- **Deja:** el despertador a [N3](../n03-correo/plan.md) y [N8](../n08-secuencias/plan.md); reglas, esperas y módulo a [N4](../n04-politicas/plan.md); algo para mandar a N3.

## Cambios al contrato

Vacía.
