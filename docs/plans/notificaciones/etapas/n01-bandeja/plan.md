# N1 · Historial de avisos

**Estado:** pendiente · [spec](spec.md) · [plan del área](../../plan.md)

**Quién:** lo programa Codex, esta entrega y las que siguen. Lo revisa quien escribió el plan, contra la especificación y la [condición de cierre](../../../../guides/condicion-de-cierre.md). Arranca con el aviso del coordinador.

**Spec:** [Historial de avisos](spec.md)

**Al terminar:** Lucía se entera de que le aprobaron la S-082, la encuentra un mes después y lo puede preguntar. También puede preguntar qué sigue esperando.

Va en tres entregas chicas: **preguntar** (B1 y B2, sin tablas), **guardar** (B3 a B10) y **la pantalla** (F1 a F4). Las tres esperan [N0](../n00-cimientos/plan.md): sin él, quien vuelve encontraría lo de antes en su chat. Las dos últimas van a la par desde el contrato.

## Contrato

### K0 · Mirar antes de tocar

Contrastar la spec con `main`: N0, Carpetas y K1 integrados, y qué dejó la base común de IA. Ver si cambió algo en el tablero aprobado. Si ya hay un ambiente con datos, N0 tiene que estar desplegado; si no, alcanza con `main`.

### K1 · Lo que comparten back y front

Primero el contrato: los modelos, las rutas nuevas y los campos que se suman, con su documento generado y los tipos del front. Fijar ahí el formato de `id` y los valores de `kind`: sin eso el front no puede arrancar. La ruta entra con su servicio y devuelve la lista vacía hasta B5: así no hay respuestas 501 que limpiar.

Las dos rutas que guardan una novedad van ya acá a las exclusiones de MCP, con su motivo: en `McpWriteCoverage.tsv` y en la lista cerrada de `CapabilityCoverageTests`, como `FormEntryRoutes`. El archivo está en su tope de 105. Si E1b ya entró, van en `CapabilityCoverage/notifications.tsv`.

| Caso | Tareas |
|---|---|
| [AV-01A · La 51 no se pierde](spec.md#aceptación-de-contrato) | B5–B6, F1–F2 |
| [AV-01B · Solo lo mío y de ahora](spec.md#aceptación-de-contrato) | B3–B5, B8, F2 |
| [AV-01D · Una por decisión](spec.md#aceptación-de-contrato) | B4, B7 |
| [AV-01E · Nunca «no hay avisos» si algo falló](spec.md#aceptación-de-contrato) | B1, B6, F1 |
| [AV-01G · El plazo lo fija Plataforma](spec.md#aceptación-de-contrato) | B4, B9, F4 |
| [AV-01F · Las preguntas, por cada canal](spec.md#aceptación-de-contrato) | B1–B2, B10 |

## Back

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| B1 · Preguntar por la campana | N0 | `Services/Notifications/NotificationListBuilder.cs`, que junta las fuentes: `NotificationService` ya usa siete de sus ocho dependencias. El área y el nombre de cada fuente en `INotificationSource`; un puerto de `Interfaces/Persistence/` que corre cada una desde un punto de retorno si hay transacción, y directo si no; `text` y `missing` en `NotificationModels.cs`; los textos `Notice.<tipo>` en los recursos de cada área; `NoticeReadSource.cs` | `FormReadSource.cs` y `HelpArticleReadSource.cs` | `NotificationServiceTests`: una rota no arrastra a las demás y se nombra solo a quien la podría ver. `NoticeReadTests` (Api.IntegrationTests): con la primera consulta de SQL rota, y con una del medio, por el chat y por HTTP; no marca leído |
| B2 · Preguntar por lo que falta aprobar | B1 y E1a de la base de IA | `FormApprovalReadSource.cs` sobre `IFormApprovalQueueService`; `my_submissions` sobre un lector nuevo de lo propio en todos los formularios; el estado como filtro y como dato en `FormRecordReadSource.cs`, y como dimensión en `FormSubmissionDatasetSource.cs`, los tres como `@2`; la descripción de `org_pending` y [su otro error](../../spec-parte-canales.md#dos-errores-de-hoy) si sigue. Las fichas de [MCP](../../../../features/mcp.md) y de [reportes](../../../../features/reportes.md) | `FormRecordReadSource.cs` | `FormApprovalReadTests` y `FormOwnSubmissionReadTests`: lo mismo que cada pantalla, y nada sin su permiso. El reporte y la búsqueda, también con una credencial, y con una que puede aprobar |
| B3 · La novedad | N0, K1 | `Domain/Notifications/NoticeEntry.cs`, con `IGrowsWithoutBound`. La carpeta es nueva: su `AGENTS.md`, su `CLAUDE.md` y su fila en [el mapa](../../../../architecture/arbol.md) | `NotificationRead.cs` | `NoticeEntryTests`: vence con el plazo que recibe, se lee una vez, y guardar no la extiende |
| B4 · La tabla y quien escribe | B3 | `NoticeEntryConfiguration.cs`; migraciones, cada una sola: `NoticeHistory` (la tabla y su función para descubrir vencidas), el reparto de N0, su restricción `NOT VALID` y `VALIDATE`; `INoticeHistoryWriter` y `NoticeHistoryWriter.cs`, en Application, porque decide si el período está vigente | `FormActionDeliveryHistoryWriter.cs`, que también escribe en la transacción de otro, y `FormCatalogReferencesBackfill` | `NoticeHistoryWriterTests`: sin período no escribe, y el mismo hecho dos veces deja una. La restricción choca con pruebas que cambian el estado de un miembro por SQL: `FormPersonDataTests`, `UserTenantAccessIndexTests`, `InvitedLoginCodeTests`, `FormsMembershipEndTests.Retention`, `WhatsAppAttentionParityTests` e `InvitationRetentionTests` |
| B5 · Leer el historial | B4 | `NoticeHistoryReader.cs`, `INoticeHistorySource`, `NoticeHistoryService.cs` y `NoticeEntriesController.cs`; la búsqueda por número | `OrganizationAuditReader.cs` con su cursor | `NoticeHistoryTests`: dos con la misma hora no se pierden; sin permiso sobre un formulario, sus novedades no están, y la página sale completa; `SearchIndexTests` y `ConstantQueryCount` |
| B6 · La campana con novedades | B5 | `NoticeHistoryNotificationSource.cs`; en `NotificationListBuilder`, el orden y `group`; en el servicio, el leído de una novedad. `FormApprovalsNotificationSource.cs` deja en el `id` solo el formulario, y está leído si nada llegó después de `ReadAtUtc`: marcar de nuevo actualiza esa fecha | `FormApprovalsNotificationSource.cs` | `NotificationServiceTests` y `NotificationsTests`: pendientes primero, 50 en total, el leído del front viejo, y aprobar la más nueva de tres |
| B7 · La primera novedad | B5 | `FormApprovalNoticeIssuer.cs`, al que `DecideAsync` ya llama en su transacción: el servicio no crece. `Modules/Forms/Services/FormDecisionNoticeHistorySource.cs` | `FormApprovalNoticeIssuer.cs` | `FormApprovalNoticeTests`: los casos de AV-01D, con dos copias |
| B8 · Se va lo que no corresponde, y el aviso en vivo | B4 | `NoticeEntriesMembershipEndParticipant.cs`; `NotificationReadCleanupJob.cs`, que entra solo donde la función dice que hay; un tipo de aviso en vivo con su guarda; `PersonalDataPurgeTests`, `StorageCrossings.txt` y el inventario | `FormsMembershipEndParticipant.cs`; `tenant.list_organizations_with_due_form_documents`, como la usa `FormDocumentRetentionRepository.cs`, y `AssistantLiveNoticeGuard.cs` | `NoticeHistoryIsolationTests`: salida, baja, vencimiento en una organización suspendida, RLS y la sesión abierta en otra organización |
| B9 · El plazo | B3 | una columna en `PlatformSettings` con su propia migración, su método y su validador, aparte de `UpdateRules`, que está en su tope de tamaño; el contrato; la fila en [lo que va en pantalla](../../../../despliegue/en-pantalla.md) | `PlatformOutboxValidity`, el último que se sumó | `PlatformSettingsTests` y `PlatformSettingsServiceTests`: AV-01G |
| B10 · Preguntar por el historial | B5, y E1a y E1b de la base de IA | `my_notice_history` en `NoticeReadSource.cs`; el artículo «Avisos» en `Help/Articles/notifications/`, con sus pasos y sus `keywords`; `NoticeScreenSource.cs` con `business.notices`, `personal.notices` y `platform.notices` | `RoleScreenSource`, de la base | la batería de `TestFeatures/ChannelQuestions/notifications`: las preguntas 1 a 5 por cada persona, y sin permiso |

## Front

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| F1 · La campana | K1 | `NotificationBell.tsx`, `NotificationList.tsx` y `useNotifications.ts`: `text` del servidor, «Ver avisos» y lo que faltó. Los dos tonos en `shared/modules/types.ts` y los dos tipos en `modules/forms/registration.ts` | — | `NotificationBell.test.tsx`: lo que faltó y lo vacío no se confunden |
| F2 · Avisos | F1 | `NotificationsPage.tsx` también en la compu, en los tres accesos, con `NoticeHistoryList.tsx` y `NoticeDetail.tsx` en `layouts/notifications/`, solo en Empresa; la entrada en `navigation/business.ts` y en «Más». Fechas con `DateText`, completas | `AuditPage.tsx` con `useCursorList`, `QuickDetail` y `SegmentedControl` | `NotificationsPage.test.tsx`: buscar, cada filtro sin resultados, guardar, volver al mismo lugar, perder el acceso con la lista abierta, Formularios apagado con y sin novedades, y todo con teclado |
| F3 · El ícono en Avisos | F2, B10 | nada: la base lo saca de `NoticeScreenSource` | — | preguntar parado en Avisos |
| F4 · El plazo | K1 | `areas/platform/settings/lib/rules.ts` y `PlatformSettingsPage.tsx`, con los otros plazos | `integrationFeedbackRetentionDays` | mínimo, máximo y conflicto |

## Verificación

E2E real y recorrido a 1440 y 390: aprobar desde otra sesión, ver la novedad llegar sola, abrirla, guardarla, buscarla, quitar a Lucía, volver a invitarla y comprobar que no está, tampoco en su chat. Romper una fuente y mirar el cartel. Galería contra `NT1-Avisos` en las cuatro marcas. Al cerrar, pasa a la [ficha](../../../../features/notificaciones.md).

**Manual,** con su «Para probar» y sus capturas: [avisos](../../../../manual/identidad/avisos.mdx), que hoy dice que un módulo puede fallar sin que la campana lo muestre; [aprobar](../../../../manual/formularios/aprobar.mdx), y [configuración de Plataforma](../../../../manual/plataforma/configuracion.mdx).

## Relación con otras etapas

- **Usa:** [N0](../n00-cimientos/plan.md); para los canales, la base común de IA: E1a (el contrato y el ícono), E1b (el control y las preguntas) y E2 (WhatsApp del empleado).
- **Deja:** dónde guardar una novedad y cómo mostrarla a [N2](../n02-escalamientos/plan.md), a Módulos y a Soporte. El punto de retorno por fuente, a cualquier lectura que junte áreas.

## Cambios al contrato

Vacía.
