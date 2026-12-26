# N2 · Recordatorios y demoras

**Estado:** pendiente · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [Recordatorios y demoras](spec.md)

**Al terminar A:** «recordame mañana a las 9 la solicitud 82» anda en la app y por WhatsApp. **Al terminar B:** «avisame si una aprobación se demora dos horas», también. Cada una con su PR y su migración. B no espera a A.

## Contrato

### K0 · Mirar antes de tocar

Contrastar con `main`: N1 en uso, qué requisito dejó la base de IA para las acciones propias, y cuánto demora admite el RabbitMQ instalado. Ver qué pide Módulos para declarar uno nuevo.

### K1 · Lo que comparten back y front

A y B publican su contrato por separado, cada uno al empezar.

| Caso | Tareas |
|---|---|
| [AV-02A · Un recordatorio, un aviso](spec.md#aceptación-de-contrato) | B1–B3, F1–F2 |
| [AV-02B · La demora se corta](spec.md#aceptación-de-contrato) | B5–B8, F3 |
| [AV-02C · De quién es la regla](spec.md#aceptación-de-contrato) | B5, B8, F4 |
| [AV-02D · «Avisame si se demora dos horas»](spec.md#aceptación-de-contrato) | B9, F5–F6 |
| [AV-02E · Sin módulo no se rompe nada](spec.md#aceptación-de-contrato) | B4–B5, B10 |

## Back

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| B1 · A · El recordatorio | N1, K1 | `Domain/Notifications/NoticeReminder.cs`, su configuración y la migración `NoticeReminders` | `WhatsAppBroadcast` (`ScheduleRevision`) | `NoticeReminderTests`: lunes, martes, lunes; hora que no existe y hora repetida |
| B2 · A · Guardar y avisar | B1 | `NoticeReminderService.cs`, `INoticeSubjectSource` con su parte en Formularios, el mensaje `notifications.reminder-due` y su consumidor | `WhatsAppBroadcastTriggerIssuer.cs` | `NoticeReminderDueTests`: dos copias, mensaje viejo, permiso perdido, la organización suspendida y el RabbitMQ caído al guardar |
| B3 · A · Rutas y limpieza | B2 | `NoticeRemindersController.cs`, fin de membresía y retención | `NoticeEntriesController.cs` | `NoticeReminderEndpointTests`: tope, conflicto y ajeno |
| B4 · A · Los canales | B2, y el requisito propio de la base de IA | `NoticeActionSource.cs`, `NoticeActionWriter.cs` y las lecturas | `RoleActionSource.cs` | preguntas 6 y 7. Con una credencial, no existe |
| B5 · B · El módulo y sus reglas | N1, K1 | `Domain/Automations/`, `Application/Modules/Automations/`, permisos, `automations` en el catálogo de módulos y migración `Automations` | el módulo Integraciones | `AutomationRuleTests`: duplicada, borrador, activar, pausar y autor que se va. Prender y apagar por organización |
| B6 · B · Abrir y cerrar esperas | B5 | `IWaitingEpisodeObserver` e `IWaitingEpisodeSource` en el núcleo; en Formularios, al pedir, decidir, corregir y anular | `WhatsAppWaitingNoticeTriggerIssuer.cs` | `AutomationWaitTests`: la decisión y el vencimiento a la vez, en los dos órdenes |
| B7 · B · Avisar | B6 | el turno por organización y su consumidor, que escribe con `INoticeHistoryWriter` | `FormActionTurnWriter.cs` | `AutomationTurnTests`: mil esperas de una organización no frenan a otra; corte a la mitad sin repetir |
| B8 · B · A quién | B7 | el lector de quienes tienen el rol y pueden ver la solicitud | `FormActionRoleGuard.cs` | `AutomationRecipientTests`: rol vacío, quien la cargó y dos reglas juntas |
| B9 · B · Los canales | B5 | lecturas, acciones, el escritor y el reporte `automation_waits` | `FormCatalogMcpWriter.cs` | preguntas 8 a 10. Activar por MCP no existe |
| B10 · B · Sacarlo | B9 | `docs/guides/quitar-automatizaciones.md` | `quitar-formularios.md` | retiro con la base vacía: build, pruebas e ingreso |

## Front

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| F1 · A · Mis recordatorios | K1 | `layouts/notifications/RemindersPage.tsx` | `AuditPage.tsx` | cumplido mientras se edita, y vacío |
| F2 · A · El diálogo | F1 | `ReminderDialog.tsx`, desde un aviso y desde la solicitud | — | hora pasada, cambio de horario, doble toque |
| F3 · B · Reglas y agenda | K1 | `src/modules/automations/pages/` con la entrada en Administración | `FormRulesPage.tsx` | pausar dice qué cancela |
| F4 · B · La regla de un rol | F3 | `AutomationRulePage.tsx` y «Probar sin enviar» | `FormRulesPage.tsx` | rol sin nadie; duplicada; borrador y activa a la vez |
| F5 · B · Avisarme si se demora | F1, tablero aprobado | `DelayAlertDialog.tsx` en el módulo, y el grupo «Si algo se demora» que aporta a Mis recordatorios por su registro | `MemberDataTab` de Formularios, que se suma a la ficha de una persona | sin módulo el grupo no está; una igual no se repite; quitarla |
| F6 · Botón y pantalla desde el chat | B4, B9 | los adaptadores en `assistantActions.ts` de cada carpeta | `roles/assistantActions.ts` | la tarjeta muestra todo lo que se guarda |

## Verificación

E2E y recorrido a 1440 y 390 con reloj controlado. A: crear desde un aviso, moverlo, ver que llega uno. B: regla propia por WhatsApp simulado, regla de rol desde borrador, una solicitud que se demora y otra que se decide a tiempo. Apagar el módulo y repetir A.

## Relación con otras etapas

- **Usa:** [N1](../n01-bandeja/plan.md). Las acciones, además, E3 de la base común de IA.
- **Deja:** reglas, esperas y módulo a [N4](../n04-politicas/plan.md) y [N8](../n08-secuencias/plan.md); algo para mandar a [N3](../n03-correo/plan.md).

## Cambios al contrato

Vacía.
