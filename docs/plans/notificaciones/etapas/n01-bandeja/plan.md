# N1 · Historial de avisos

**Estado:** pendiente · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [Historial de avisos](spec.md)

**Al terminar:** Lucía se entera de que le aprobaron la S-082, la encuentra un mes después y lo puede preguntar. Una migración.

Va en tres entregas chicas: **preguntar** (B1 y B2, sin tablas), **guardar** (B3 a B9) y **la pantalla** (F1 a F3). La primera puede salir antes que N0. Las otras dos van a la par desde el contrato.

## Contrato

### K0 · Mirar antes de tocar

Contrastar la spec con `main`: N0 desplegado, Carpetas y K1 integrados, y qué dejó la base común de IA. Ver si cambió algo en el tablero aprobado.

### K1 · Lo que comparten back y front

Primero el contrato: los modelos, las tres rutas nuevas y los campos que se suman, con su documento generado y los tipos del front. La ruta entra con su servicio y devuelve la lista vacía hasta B5: así no hay respuestas 501 que limpiar.

| Caso | Tareas |
|---|---|
| [AV-01A · La 51 no se pierde](spec.md#aceptación-de-contrato) | B5–B6, F1–F2 |
| [AV-01B · Solo lo mío y de ahora](spec.md#aceptación-de-contrato) | B3–B5, B8, F2 |
| [AV-01D · Una por decisión](spec.md#aceptación-de-contrato) | B4, B7 |
| [AV-01E · Nunca «no hay avisos» si algo falló](spec.md#aceptación-de-contrato) | B1, B6, F1 |
| [AV-01F · Las preguntas, por cada canal](spec.md#aceptación-de-contrato) | B1–B2, B9 |

## Back

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| B1 · Preguntar por la campana | E1a de la base de IA, para publicarla | `text` y `partial` en `NotificationModels.cs` y `NotificationService.cs`; los textos `Notice.<tipo>` en los recursos de cada área; `Services/Notifications/NoticeReadSource.cs` | `FormReadSource.cs` | `NotificationServiceTests`: una fuente rota prende `partial`. `Api.IntegrationTests/Notifications/NoticeReadTests.cs`: con la primera consulta de SQL rota no contesta vacío, y no marca leído |
| B2 · Preguntar por lo que falta aprobar | B1 | `Modules/Forms/Services/FormApprovalReadSource.cs` sobre `IFormApprovalQueueService`; dimensión `state` en `FormSubmissionDatasetSource.cs` | `FormRecordReadSource.cs` | `FormApprovalReadTests`: igual que la pantalla, y nada sin `formapprovals.decide`. El reporte, también con una credencial |
| B3 · La novedad | N0, K1 | `Domain/Notifications/NoticeEntry.cs` | `NotificationRead.cs` | `NoticeEntryTests`: vence, se lee una vez, y guardar no la extiende |
| B4 · La tabla y quien escribe | B3 | `NoticeEntryConfiguration.cs`, migración `NoticeHistory` (con el reparto de N0 y su restricción), `INoticeHistoryWriter` y `NoticeHistoryWriter.cs` | `LiveNoticeOutbox.cs` | `NoticeHistoryWriterTests`: sin período no escribe, y el mismo hecho dos veces deja una |
| B5 · Leer el historial | B4 | `NoticeHistoryReader.cs`, `INoticeHistorySource`, `NoticeHistoryService.cs` y `NoticeEntriesController.cs` | `OrganizationAuditReader.cs` | `NoticeHistoryTests`: dos con la misma hora no se pierden; una página de invisibles sigue sin decir cuántas había; las consultas no crecen con las filas |
| B6 · La campana con novedades | B5 | `NoticeHistoryNotificationSource.cs`, y en `NotificationService` el orden, `group` y el leído de una novedad | `FormApprovalsNotificationSource.cs` | `NotificationServiceTests` y `NotificationsTests`: pendientes primero, 50 en total, y el leído del front viejo |
| B7 · La primera novedad | B5 | `FormApprovalService.DecideAsync` y `Modules/Forms/Services/FormDecisionNoticeSource.cs` | `FormApprovalNoticeIssuer.cs` | `FormApprovalNoticeTests`: los casos de AV-01D, con dos copias |
| B8 · Se va lo que no corresponde | B4 | `NoticeEntriesMembershipEndParticipant.cs`, `NotificationReadCleanupJob.cs` con su consulta previa, `TableRetention.txt` y el inventario | `FormsMembershipEndParticipant.cs` y `FormDocumentRetentionJob` | `NoticeHistoryIsolationTests`: salida, baja, vencimiento en una organización suspendida y RLS |
| B9 · Preguntar por el historial | B5, y E1b de la base de IA para el control | `my_notice_history` en `NoticeReadSource.cs`; el artículo «Avisos» en `Help/Articles/notifications/`; exclusiones en `CapabilityCoverage/notifications.tsv` | — | la batería de preguntas 1 a 5, y sin permiso |

## Front

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| F1 · La campana | K1 | `NotificationBell.tsx`, `NotificationList.tsx` y `useNotifications.ts`: `text` del servidor, «Ver avisos» e «Información parcial» | — | `NotificationBell.test.tsx`: parcial y vacío no se confunden |
| F2 · Avisos | F1, tablero aprobado | `NotificationsPage.tsx` también en la compu, con `NoticeHistoryList.tsx` y `NoticeDetail.tsx` en `layouts/notifications/`; la entrada en `navigation/business.ts` y en «Más» | `AuditPage.tsx` con `useCursorList`, y `QuickDetail` | `NotificationsPage.test.tsx`: buscar, guardar, volver al mismo lugar y perder el acceso con la lista abierta |
| F3 · Contexto para el ícono | F2 y E1a de la base de IA | `useAssistantContext` en la página | la receta de la base | la guarda de páginas sin contexto |

## Verificación

E2E real y recorrido a 1440 y 390: aprobar desde otra sesión, ver la novedad llegar sola, abrirla, guardarla, buscarla, quitar a Lucía, volver a invitarla y comprobar que no está. Romper una fuente y mirar el cartel. Galería contra `NT1-Avisos` en las cuatro marcas. Al cerrar, pasa a la [ficha](../../../../features/notificaciones.md) y a los manuales de [avisos](../../../../manual/identidad/avisos.mdx) y de aprobaciones.

## Relación con otras etapas

- **Usa:** [N0](../n00-cimientos/plan.md); para los canales, la base común de IA: E1a (el contrato y el ícono), E1b (el control y las preguntas) y E2 (WhatsApp del empleado).
- **Deja:** dónde guardar una novedad y cómo mostrarla a [N2](../n02-escalamientos/plan.md), a Módulos y a Soporte.

## Cambios al contrato

Vacía.
