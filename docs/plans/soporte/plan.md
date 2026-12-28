# Soporte · Plan por entregas

_Fecha de origen · 2026-12-16_

**Estado:** pendiente · rehecho el 26/12/2026. S1 se programa apenas esté en `main` el período de membresía (N0 de Notificaciones). Sus canales entran detrás, con la Base común de IA. Ninguna tarea empezó.

**Quién:** lo programa Antigravity, esta entrega y las que siguen. Lo revisa quien escribió el plan, contra la especificación y la [condición de cierre](../../guides/condicion-de-cierre.md). Arranca con el aviso del coordinador.

**Spec:** [Soporte](spec.md) · [Casos de S1](spec-parte-casos.md) · [Canales y preguntas](spec-parte-matriz-y-auditoria.md) · [H1–H9 y X1–X5](spec-parte-contratos-y-pruebas.md) · [Cómo se cierra](spec-parte-cierre.md) · [Diseño](diseno-v3f.md).

## Las entregas

| Entrega | Arranca con |
|---|---|
| S1 · Pedir y ver | N0. Los canales, cada parte de la Base de IA. Carpetas ya dejó el menú en `main` |
| S2 · Conversar | S1 en `main` |
| S4 · Parecidos | S2 en `main` |
| S2b · Avisos por WhatsApp | S2 en `main`. La plantilla, solo para después de 24 horas |
| S6 · Fallas automáticas | S2 en `main` |
| S7 · Por el número de la plataforma | S1 y S2b en `main`: tocan el mismo WhatsApp |
| S3 · Video | S1 en `main`. Va después por prioridad |
| S5 · Clasificación | S1 en `main` y permiso para gastar en probarla |

Cada una es un PR del back y otro del front. S1 son dos pares: la pantalla (K1 a B7, B9 y F1 a F6) y los canales (B8a, B8b y F7). S4 y S2b van a la par; S6 y S7, también.

## Forma de trabajo

Primero el contrato (K), con OpenAPI y los tipos del front. Después back y front a la par, con TDD donde hay lógica. **R** marca lo que la revisión mira con lupa: permisos, aislamiento, privacidad y lo que sale a un tercero. Todo se prueba con el Jira simulado: ningún agente toca SOP ni su clave.

**Vale en todas las tareas.** La regla de negocio vive en Domain o en el servicio. Cada método público pasa por `OperationLog` y guarda una sola vez. Un helper lleva un sufijo de la lista cerrada y nunca abre el guardado. Las fechas van en UTC y se muestran completas, en la zona de quien mira. Los textos, en es y en. Cada clase o archivo con lógica dice arriba, en una línea, para qué existe. Cada pantalla anda con teclado y a 320. Cada tarea trae su prueba, su página del manual y su migración, con un `Down` que se niega si hay datos y su ida y vuelta probada. Ninguna prueba se afloja ni sube una línea base: `StorageCrossings.txt` suma solo los cruces de la spec, con su corte.

## S1 · Pedir y ver

**T23 · KAN-811.** AB-406 era el borrador de Soporte. Probar que el error sugerido, adjunto y contexto no se hereden al cambiar de cuenta, acceso, organización o empresa en el mismo navegador, incluso con Atrás o una respuesta tardía.

### Contrato

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| K0 · Lo que entró antes | Confirma en `main` cada fila de «Qué verificar al arrancar», si ya está el historial de avisos y la última migración. Lo que difiera va a «Cambios al contrato» | — | Que `alinear-etapas` nombre a Soporte (H9) | — |
| K1 · R · Contrato, permisos y módulo | `HelpdeskFeature.cs` y su contribuidor, apagado de entrada, que sin Jira configurado no declara el módulo. `Permissions.Helpdesk` (`Request`, `ReadAll`), sin que uno incluya al otro, y `PlatformPermissions.Helpdesk.Read`, con sus textos. `Permissions.EveryActiveMember`: una sola función lo suma a lo efectivo de un miembro activo, nunca a lo asignado ni a una integración. La usan `PermissionService` y `DelegationPermissionsResolver`: sin el segundo, quien administra no podría darlo. Queda en `docs/rules/permisos.md`, junto con `HasAnyPermissionAttribute.cs`: un pedido se abre con cualquiera de los dos, y decide D1. `HelpdeskRequestErrors.cs`, contratos HTTP y rutas con 501. Migración: los dos permisos al Dueño y el de Plataforma al operador inicial. Las carpetas nacen con su `AGENTS.md`, su `CLAUDE.md`, su fila en `arbol.md` y su destino en `scripts/tocado/destinos.mjs` | `AssistantFeatureDefinitionContributor.cs`, `BusinessFormEntryController.cs`, `20261212141500_SystemRoleFormRulesPermissions.cs` y `20261209200112_PlatformOperatorIntegrationPermissions.cs` | `AccessDeclarationTests`, `ModuleControllersTests`, `ModuleIsolationTests`, `HarnessTests`, `destinos.test.mjs`, `PermissionInclusionsTests`, `DelegatedAdministrationTests`, `ClosedStageNo501ContractTests` y `RouteIsolationMatrixTests`. En `PermissionAuthorizationTests`: pasan quien no tiene roles y quien tiene uno de una sola empresa; no pasan un suspendido, alguien de otra organización ni una integración sin el permiso. El Inicio de cada uno no cambia | K0 |

### Back

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| B1 · R · El pedido y quién lo ve | `Domain/Helpdesk/` con `HelpdeskRequest` y sus transiciones, `HelpdeskParticipant` y `HelpdeskRequestFile`, ninguna `IAuditable`. `HelpdeskAccessPolicy.cs`, D1 en una función pura. `HelpdeskRequestService.cs` limpia el título y el detalle con `TextNormalizer`, que en un formulario con archivos no corre solo, valida afuera y crea bajo la guarda de la cuenta y el bloqueo de la persona. Ahí cuenta la última hora y descarta una pantalla, una ruta o un código que no son de la app. Ningún pedido muestra esos textos en `ToString()`. `HelpdeskRequestQueryService.cs`, su reader y `HelpdeskRequestIdempotencyContributor.cs`. Si N1 no lo hizo, el reparto completo de N0 y su restricción, en dos migraciones. Su cruce, en `StorageCrossings.txt` | `FormEntrySubmitService.cs`, `FormEntryIdempotencyContributor.cs` y `FormEntryAccessGuard.cs` | SP-01 a SP-04 y SP-10 con dos copias, y la auditoría sin rastro de un privado. `DataClassificationTests`, `StorageLocationTests`, `SortIndexTests`, `SearchIndexTests`, `ConstantQueryRouteInventoryTests`, `GrowingCollectionContractTests` y un caso en `SensitiveToStringLoggingTests`. La lista hace las mismas consultas con 10 filas y con 100 | K1 y N0 |
| B1b · R · Abrir por MCP | `HelpdeskActionSource.cs` con `helpdesk.create@1`, su escenario en `TestFeatures/AssistantActions/` y `HelpdeskMcpWriter.cs`, como los escribe hoy cualquier módulo: deja el recibo en la transacción del alta y una entrada de auditoría sin título ni texto. El chat todavía no la ofrece | `FormCatalogMcpWriter.cs` y `OrganizationUserActionSource.cs` | SP-10 por MCP. `CapabilityCoverageTests`, `AssistantActionDeclarationTests` y `McpDocumentationTests` | B1 |
| B2 · R · Capturas | `HelpdeskFileUseContributor.cs`, la ruta de la captura y `HelpdeskUploadSlotAttribute.cs`: toma lugar antes de leer el cuerpo, con `[RequestSizeLimit]` según los máximos, mira el tope por hora antes de abrir las capturas y las limpia de a una. En el núcleo, `FileUseDefinition` suma «limpiar la imagen» y `FileIntake.cs` la endereza, la vuelve a codificar sin los datos de la cámara y recalcula hash, peso y medidas, solo para quien lo pide. Queda en `docs/rules/archivos.md`. Es la misma pieza que después usa el [logo de Marca](../plan-de-desarrollo.md#seis-desarrollos-en-tandas): si ya está en `main`, se reusa | `FormsFileUseContributor.cs` y `FormsEntryUploadSlotAttribute.cs` | SP-09, con la tanda de imágenes enormes. `RequestBodyLimitTests`. En `FileIntakeTests`, una foto girada y con ubicación entra derecha y sin ella, y un uso que no lo pide queda igual | B1 |
| B3 · Topes de Plataforma | `HelpdeskSettings.cs`, su servicio y `PlatformHelpdeskSettingsController.cs`, con mínimo, máximo, motivo y versión. Rechaza un plazo sin cambios menor que el de cerrado | `PlatformFormSettingsController.cs` y su servicio | `HelpdeskSettingsTests`: 403 sin segundo factor, 409 con versión vieja y el valor nuevo rige en otra copia | K1 |
| B4 · R · La cola y la bandeja | Alta de la cola `helpdesk`: `dispatch.routes`, `route_message` y `hold_turn` en una migración, `LocalQueueCutover.cs`, `recuperar-colas.sql`, `docs/despliegue/base-de-datos.md` y `configuracion.json`. `HelpdeskSyncService.cs` es el turno `helpdesk.sync-requests` y solo reparte: cada paso es un servicio con su contrato, que guarda una vez por método. El primero, `HelpdeskInboxService.cs`, guarda la fila de `platform.HelpdeskTickets`, por revisión. `PlatformHelpdeskService.cs` y su controller: la lista sale de la central; abrir un pedido o una captura entra con `PlatformActionGuard`. Él y `PlatformScopeAccessService.cs`, que hoy guardan el evento sin detalle, suman qué pedido fue y si era privado. `HelpdeskDeliveryNotificationSource.cs` avisa a quien tiene el permiso, sin el título, si algo lleva más de una hora sin pasar | `WhatsAppChatFileService.cs`, `FormsQueuedMessageContributor.cs`, `FormActionTurnWriter.cs`, `AssistantBudgetRecheckRoute`, `AccountRecoveryReader.cs` e `IntegrationCredentialScopeGuard.cs` | SP-08. `TransactionBoundaryTests`, `MessagingSchemaDriftTests`, `BackgroundCatalogTests`, `ExternalWaitQueueTests`, `QueuedMessageFairnessArchitectureTests`, `TenantScopeUsageTests`, y que `aspire run` arranque. El turno repetido o desordenado no vuelve atrás | B1 |
| B5 · R · La salida a Jira | `HelpdeskDeliveryService.cs`, segundo paso: un método anota antes de llamar a Jira y otro, lo que contestó. Entre los dos, `HelpdeskTicketIssuer.cs` busca y crea, sin guardar nada. El ticket lleva el enlace a la bandeja, sin las capturas ni quién pidió. `IHelpdeskTicketClient.cs` y `JiraTicketClient.cs`, sin reintentos propios ni cuerpos en los logs. `HelpdeskOptions` valida al arrancar. **Un corte no gasta intentos.** Lo de una cuenta dada de baja no sale. El doble, `scripts/jira-simulado/servidor.mjs`, lo levantan `AppHost.cs` en desarrollo, el E2E y el recorrido; las pruebas del back usan su propio manejador | `WhatsAppMetaGraphClient.cs` y `FormActionModuleGuard.cs` | SP-05, SP-06, X5 y `NoExternalCallInsideTransactionTests`. Con 200 pendientes de una organización, el de otra sale en el turno siguiente | B4 |
| B6 · R · La señal y el estado | `HelpdeskStatusService.cs`, tercer paso: relee si una señal lo pidió y cambia el estado solo si es más nuevo. `HelpdeskWebhookController.cs` y su servicio: firma sobre los bytes, ubica en la central y anota en la organización. `HelpdeskDailyJob.cs`, una vez por día, llama a `HelpdeskReconcileService.cs`, que anota lo que Jira dice distinto. `Helpdesk` al final de `LiveNoticeKind` y su tema en `LiveNoticeStreamResult.cs`; el aviso va a cada participante y a quien puede ver los de todos, y `HelpdeskLiveNoticeGuard.cs` relee el pedido con `HelpdeskAccessPolicy`, en la organización abierta | `WhatsAppWebhookController.cs` y `AssistantLiveNoticeGuard.cs` | SP-07, X4 y la parte de S1 de H1 y H2. Mil señales iguales dejan una sola relectura. Con la conexión abierta no les llega nada a Bruno, de un privado; a Lucía en Bosque, de uno de Delta; ni a Lucía reingresada, de los viejos | B5 |
| B7 · R · Conservar, dar de baja, apagar y retomar | `HelpdeskRetentionService.cs`, que `HelpdeskDailyJob.cs` llama después de leer Jira, también con el módulo apagado: borra entero lo vencido, en cualquier estado, y libera sus archivos. Saltea lo anotado para releer y, si la lectura falló, lo cerrado y vinculado. `HelpdeskAccountDeletionParticipant.cs`, con su cruce en `StorageCrossings.txt`. Los turnos preguntan si el módulo está prendido con `IPlatformTenantFeatureAvailability`. `HelpdeskModuleActivationObserver.cs` retoma al prender y `HelpdeskSafetyNetParticipant.cs`, al arrancar, solo donde hay algo pendiente | `FormDocumentRetentionService.cs`, su trabajo, `FormsAccountDeletionParticipant.cs`, `FormsModuleActivationObserver.cs`, `FormActionSafetyNetParticipant.cs` y `FormsModuleOffKeepsDataTests.cs` | SP-11 y SP-15. `TableRetentionTests` y la guarda propia de datos personales | B6 |
| B8a · R · Consultar por los canales | `HelpdeskReadSource.cs`, `PlatformHelpdeskReadSource.cs`, `HelpdeskRequestDatasetSource.cs` y `HelpdeskScreenSource.cs`, con sus textos y ejemplos en los recursos del módulo. Cuatro artículos en `Help/Articles/helpdesk/`, `CapabilityCoverage/helpdesk.tsv`, las preguntas en `TestFeatures/ChannelQuestions/helpdesk` y los ejemplos de MCP en la ficha. Si la Base de IA ya entró, las pantallas y las exclusiones van en la primera parte | `FormReadSource.cs` y `FormCatalogDatasetSource.cs` | SP-13. `CapabilityDeclarationTests`, `CapabilityCoverageTests` y `McpDocumentationTests`. Lo excluido, llamado por su nombre, no hace nada. La conversación guardada no trae el detalle ni el título de un privado ajeno, y una baja borra de ahí el nombre de quien pidió | B1, B3, B4, y E1a y E1b. Por WhatsApp, E2 |
| B8b · R · Pedir desde el chat | La acción suma `ConfirmIn` en el chat y `NeedsScreen` si es privado o no entra en la tarjeta. El escritor de B1b sirve también para WhatsApp. Los casos para calificarla | La acción de invitar, de la Base de IA | SP-14. `AssistantActionCatalogTests`: la tarjeta muestra todo lo que se guarda | B8a y E3 |
| B8c · Un tope desde el chat del operador | `helpdesk.settings.edit@1`, siempre con pantalla y segundo factor. No frena el cierre de S1 | `PlatformTenantActionSource`, de la Base de IA | 409 con versión vieja y el motivo vacío | B8a y E4, con la enmienda de la 0068 |
| B9 · Documentos y retiro | `docs/features/soporte.md`, `docs/guides/quitar-soporte.md` y `docs/despliegue/jira.md`, con sus claves en `configuracion.json`. El texto para la privacidad: qué recibe soporte y qué queda en Jira. En `docs/operations/runbook.md`, qué hacer si por acá llega un pedido de datos personales | La ficha y la guía de Integraciones | `ModuleRemovalGuideTests`, `ConfigurationInventoryTests` y `build.test.mjs`. Quitado una vez con la base vacía | B1 a B7. Lo de los canales, con B8b |

**Si llega mil veces.** Un pedido es una fila con tope por hora y sin correo. A Jira va de a uno por organización. Nada consulta por reloj, salvo la lectura diaria de Jira y la limpieza.

### Front

En `src/modules/helpdesk/`.

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| F1 · Módulo y contrato | La carpeta con sus punteros y su fila en `arbol.md`, `registration.ts` en `moduleComposition.ts`, `paths.ts` (`/org/soporte` y `/plataforma/soporte`), los clientes y los textos. Un lugar nuevo al pie del menú, sobre Administración: `placement` en `shared/modules/types.ts` y `Sidebar.tsx`; en el teléfono, en «Más» | `modules/integrations/` | `harness.test.ts`, `npm run tamano` y Zod estricto contra los ejemplos. El menú con y sin módulo y con un panel abierto, en las cuatro marcas | K1. El menú, Carpetas |
| F2 · R · La lista y un pedido | `HelpdeskPage.tsx` con «Míos / De todos», filtros en la dirección y aviso en vivo (`liveNotices.ts`), y `RequestPanel.tsx`. «Estado» suma «Abiertos», y «De todos», la fecha y la persona | La lista de Usuarios, el panel de Documentos recibidos y `SegmentedControl.tsx` | SP-02 a SP-04 y SP-07 desde la pantalla: vacío inicial y tras volver, enlace directo, 403, 404, cambio de organización, teclado y 320 px | F1 |
| F3 · R · Nuevo pedido | `NewRequestPage.tsx` y su formulario, que F4 vuelve a usar: privacidad y lo que recibe soporte antes de enviar, capturas con su aviso de datos ajenos, revisión en el teléfono y borrador en memoria. Se completa desde una propuesta | `useFormEntryUpload.ts`, `useFileUpload.ts` y `useIdempotentMutation.ts` | SP-01, SP-09 y SP-10. Corregir y reintentar conserva lo escrito. Cerrar sesión lo borra | F1 |
| F4 · R · Reportar una falla | El aviso de error admite una acción que aporta un módulo (`queryClient.ts`, `sonner.tsx` y `shared/modules/types.ts`) y el marco monta lo que abre (`PrivateLayoutFrame.tsx`). «Reportar el problema» muestra el formulario de F3 en `SidePanel` o, en el teléfono, en `Sheet`, sin navegar | `toastErrorWithCode` y `EntryPanel.tsx`, que ya carga una respuesta en un panel | SP-12, con `Esc` y el foco de vuelta donde estaba. Sin el módulo, con un diálogo abierto o en una validación queda «Copiar código», como hoy | F3 |
| F5 · La bandeja | `PlatformHelpdeskPage.tsx` en Gestión, con su panel, las capturas de a una y el enlace a Jira | `areas/platform/recoveries/` | SP-05 y SP-08 desde la pantalla: falta pasarlo a Jira, frenado, sin permiso y organización cerrada | F1 y B4 |
| F6 · Configuración de Soporte | `PlatformHelpdeskSettingsPage.tsx` en Administración | `PlatformFormSettingsPage.tsx` | Segundo factor, 409 con lo escrito a la vista, mínimo, máximo y un plazo más corto que el otro | F1 y B3 |
| F7 · La tarjeta | El adaptador de F3 suma `save` y qué refresca | `areas/business/roles/assistantActions.ts` y `useAssistantProposal.ts` | SP-14 desde la app y la pregunta 1 con el panel abierto y cerrado | F3 y B8b |

### Quién responde por cada caso

| Caso | Tareas responsables |
|---|---|
| [SP-01](spec-parte-casos.md#aceptación-de-contrato) | B1, B5, F3 |
| [SP-02](spec-parte-casos.md#aceptación-de-contrato) | B1, B2, B6, F2 |
| [SP-03](spec-parte-casos.md#aceptación-de-contrato) | B1, B6, F2 |
| [SP-04](spec-parte-casos.md#aceptación-de-contrato) | B1, B6, B8b, F2 |
| [SP-05](spec-parte-casos.md#aceptación-de-contrato) | B4, B5, F5 |
| [SP-06](spec-parte-casos.md#aceptación-de-contrato) | B5 |
| [SP-07](spec-parte-casos.md#aceptación-de-contrato) | B6, F2 |
| [SP-08](spec-parte-casos.md#aceptación-de-contrato) | B4, F5 |
| [SP-09](spec-parte-casos.md#aceptación-de-contrato) | B2, B5, F3 |
| [SP-10](spec-parte-casos.md#aceptación-de-contrato) | B1, B1b, B2, F3 |
| [SP-11](spec-parte-casos.md#aceptación-de-contrato) | B7, B8a, F1 |
| [SP-12](spec-parte-casos.md#aceptación-de-contrato) | F4 |
| [SP-13](spec-parte-casos.md#aceptación-de-contrato) | B8a |
| [SP-14](spec-parte-casos.md#aceptación-de-contrato) | B8b, F7 |
| [SP-15](spec-parte-casos.md#aceptación-de-contrato) | B5, B6, B7 |

De la [parte de lo que sigue](spec-parte-contratos-y-pruebas.md#controles-previos), S1 cumple H1 y H2 (B6), H3 (B1, B6, B8b y F2), H8 (K1, B1b y B8a), H9 (K0), X1 (B1), X4 (B6) y X5 (B5).

### Si algo se demora

- **Sin N0** se adelanta lo que no guarda autoría: K1, B3, el doble de Jira con su cliente y la limpieza de imágenes.
- **Sin la Base de IA** va todo menos B8a, B8b, B8c y F7, y la pantalla se puede usar. S1 no se da por terminada sin B8a, B8b y F7.

### Cómo arrancar cada parte

**Contrato y back.**

> Programá K0, K1, B1 a B7 y B9 de S1 en `docs/plans/soporte/plan.md`, en ese orden. B8a y B8b van cuando entre su parte de la Base de IA. Leé primero la spec, sus casos y la parte de canales. Quién ve un pedido lo decide una sola función, que usan todos: lista, detalle, capturas, totales, avisos en vivo, IA y MCP. No sumes nada de S2 en adelante.

**Front.**

> Programá F1 a F6 de S1 en `docs/plans/soporte/plan.md` del back, con el contrato de K1. F7 va detrás de B8b. Mandan los tableros de «Pantallas» de la spec, con los cambios de `diseno-v3f.md`. Qué se puede hacer lo dice `can`. Al cerrar sesión o cambiar de organización no queda borrador, captura ni consulta.

## Las entregas siguientes

**S2 · T23 · KAN-812.** Simular páginas de Jira cortas con total mayor, desplazamiento repetido, salto, error intermedio y comentario interno entre dos públicos. No reemplazar historial ni avanzar marca hasta validar continuidad y completitud. Reintento idempotente sin retirar comentarios previos por una página parcial.

[Su contrato](spec-parte-contratos-y-pruebas.md#contrato-de-las-entregas-siguientes) se confirma contra el código en cada K. «¿Se arregló?» y borrar son de S2 (KAN-812), aunque sus tickets los repartían con S6 (KAN-816) y S3 (KAN-813): se ajustan al tomarlos.

### S2 · Conversar

| Tarea | Qué hace | Prueba |
|---|---|---|
| K2 · Contrato de S2 | Rutas, `helpdesk.delete`, que incluye la lectura total, `platform.helpdesk.manage` y los días para contestar | Contrato, permisos y el front anterior sin romperse |
| B10 · R · Leer la conversación | `HelpdeskMessages` y `HelpdeskFacts`. La relectura suma historial y comentarios completos | H1, H2 y X2. Quien empieza con `#cliente` no aparece como Soporte |
| B11 · R · Responder | Otro paso del mismo turno, después de lo que ya esperaba | X1 y X5. Acuse perdido: un solo comentario |
| B12 · R · ¿Se arregló? | Confirmar comenta. «Sigue pasando» reabre y comenta una vez. El plazo lo mira el reloj | Dos resoluciones, confirmación vieja, seguidor, vencida y transición ya hecha |
| B13 · Novedades | Comprobante de lectura y aviso en vivo. Con N1 en `main`, `HelpdeskNoticeHistorySource.cs`; si no, `HelpdeskNotificationSource.cs` en la campana de hoy | H5 y D4. Un hecho repetido avisa una vez. A quien perdió el acceso no le aparece |
| B14 · R · Borrar y destrabar | Borrar lo cerrado con sus capturas. El operador resuelve un vínculo dudoso o un pedido frenado, con motivo y segundo factor | Con algo por salir, no se borra. Un privado ajeno da 404 |
| B15 · Canales de S2 | `my_helpdesk_messages@1`, `org_helpdesk_request@1` y las tres acciones | Las preguntas 1, 12 y 14. Consultar no marca leído |
| F8 · R · La conversación | El hilo y la caja en el panel, y las filas con novedades | Dos pestañas, página que falla, respuesta que no salió y pérdida de acceso con texto escrito |
| F9 · ¿Se arregló? y borrar | La pregunta con su plazo, y la confirmación para borrar | Explicación obligatoria al reabrir, doble toque y enlace a algo borrado |

### S4, S2b, S6, S7, S3 y S5

| Tarea | Qué hace | Prueba |
|---|---|---|
| B16 · S4 · Buscar parecidos | `HelpdeskSimilarReader.cs` con índice GIN, hasta tres | Acentos y comienzos de palabra. Un privado nunca aparece. Lo buscado va en el cuerpo y no queda en los logs |
| B17 · R · S4 · Sumarse | Participante nuevo y comentario en Jira, bajo el bloqueo del pedido | X3 y D5. Doble toque, cierre a la vez y quien vuelve a entrar |
| F10 · S4 · Sugerencias | Dentro del alta, sin perder el borrador. La tarjeta del chat ofrece el parecido | Respuestas fuera de orden y cerrado mientras lo lee |
| B18 · R · S2b · Mandar por el número de la plataforma | `IServiceNoticeSender`, su versión apagada y la de WhatsApp: texto con la ventana abierta, plantilla después | X3 y X5. Ventana que vence en la cola, sin plantilla, sin teléfono y número desconectado |
| B19 · R · S2b · A quién y de qué | `IServiceNoticePreference`, los tres interruptores y el silencio por pedido. Agrupa por episodio y persona | Dos organizaciones con la misma cuenta. Silencio que vence. Contestar el aviso devuelve el enlace |
| F11 · S2b · Elegir de qué enterarse | «Avisos del pedido» en el panel y las preferencias | Dos sesiones a la vez y número sin verificar |
| B20 · S6 · Capturar sin frenar | La falla va a una cola acotada en memoria, con lo descartado contado. Quedan afuera las de Soporte, la base y RabbitMQ | Una tormenta no demora un pedido ni se llama a sí misma |
| B21 · R · S6 · Incidentes | Uno por huella y ámbito, tope diario, contador y una reapertura | H4. La misma falla en dos organizaciones y en Plataforma son tres cosas. Un mensaje con un correo no llega al diagnóstico |
| F12 · S6 · Ver las del sistema | La fila en «De todos» y el diagnóstico en la bandeja | Quitar la lectura total con la ficha abierta |
| B22 · R · S7 · La opción «Soporte» | `WhatsAppBotAction.Support` al final del enumerado, y un puerto neutral que Soporte implementa | H7. Retirar Soporte deja el ingreso, los equipos y las respuestas igual |
| B23 · R · S7 · El recorrido guiado | `HelpdeskChatDrafts`, un paso por mensaje, y el alta con la identidad de esa cuenta | D3. Quien solo atiende Consultas no lee el texto. El mismo mensaje en dos copias |
| F13 · S7 · La opción en la configuración | En «Respuestas automáticas» de Plataforma, con su tablero | Con el módulo apagado se ve por qué no se puede elegir |
| B24 · R · S3 · Permiso y subida | `IFileUploadGrants` y su versión por la Api. Partes de 4 MB, un archivo por pedido, sin la ubicación | H6, y limpiar lo abandonado |
| B25 · R · S3 · Verlo por partes | Lectura por rangos en el puerto de archivos y permiso corto de reproducción | Quitar el acceso entre dos rangos |
| F14 · R · S3 · Grabar | Aviso, permiso del navegador y barra visible al navegar | Negar, cancelar, llegar al límite y cambiar de organización: no queda nada grabando |
| F15 · S3 · Subir y ver | Progreso, reanudar, renovar y el visor | Cortar al 64 % y quitar el video sin perder el texto |
| B26 · R · S5 · Ordenar el pedido | El puerto neutral, su versión apagada y la del Asistente, con su cupo y su libro de gasto | Sin IA, sin cupo, tarde o con una opción inventada: sale igual y una sola vez |
| F16 · S5 · «Lo ordena» | Una línea en lo que recibe soporte | Nunca muestra prioridad, componente ni motivo |

## Para usarlo en serio

No frena la programación. Lo hace o lo autoriza Ezequiel.

- **`soporte_novedad`,** en los dos idiomas: aprobada por Meta en la cuenta de prueba el 26/12/2026, como aviso de servicio. Se aprueba otra vez en la de producción, cuando haya cuenta y dirección, porque su botón lleva fija la dirección. Al programar S2b, sus filas van en [las plantillas](../../operations/whatsapp-plantillas.md).
- **Con S1 lista:** crear en Atlassian una cuenta de servicio que vea solo SOP y cargar su clave en el lugar de los secretos. Autorizar unos USD 3 para probar la acción con la IA de verdad. Publicar la privacidad nueva, que cada persona acepta al entrar.
- **Con una dirección pública:** crear la señal de Jira con su secreto, filtrada por la etiqueta de esta instalación. Antes, probar con dos instalaciones que ninguna recibe lo de la otra.
- **Con S2:** prenderlo con organizaciones de verdad.

## Con quién se cruza

| Pieza | Con quién | Cómo se evita |
|---|---|---|
| `Permissions.cs`, `PermissionService.cs`, `PlatformPermissions.cs` y sus textos | Módulos, Notificaciones y paneles | Solo en K1 y K2. La migración se rehace sobre la última |
| `LiveNotice.cs`, `LiveNoticeStreamResult.cs` y `liveNotices.ts` | Contrato de almacenamiento, Módulos y Notificaciones | El valor nuevo, al final |
| `PlatformActionGuard.cs` y `PlatformScopeAccessService.cs` | Módulos y N5 de Notificaciones | El dato nuevo es optativo: quien ya los usa no cambia |
| `route_message` y `hold_turn` | Trabajos de fondo | Una migración abierta por vez, sobre la última versión de la función |
| `Sidebar.tsx`, `shared/modules/types.ts` y «Más» | Carpetas | Después de ella, una entrada por vez |

## Revisión y cierre

La revisión de cada entrega recorre [cómo se cierra](spec-parte-cierre.md) fila por fila y busca, además de lo de siempre: que nada delate un privado (un total, un error, un aviso en vivo, la auditoría, una conversación); que nada del período anterior reviva; que a Jira no vayan capturas, quién pidió ni un dato que la pantalla no mostró, y que los logs no tengan títulos, textos ni enlaces.

**Cambios al contrato.** Vacío al empezar.

## Verificación de la etapa soporte

Sobre una copia del corte, con el Jira simulado, tres personas, dos organizaciones y una cuenta en las dos.

- **E2E real:** `scripts/test-e2e-real-soporte.mjs` del front, con los casos de la entrega.
- **Recorrido:** `scripts/recorrido-usuario-soporte.mjs`, a 1440 y 390. Intenta romperlo: doble envío, dos pestañas, permiso quitado con el panel abierto, volver a entrar y un corte a mitad de una captura.
- **Galería:** los tableros según [diseño](diseno-v3f.md#qué-tablero-manda-hoy), en las cuatro marcas, los dos idiomas y a 320.
- **Preguntas:** las de la [parte de canales](spec-parte-matriz-y-auditoria.md#las-preguntas), por los tres canales y sin el permiso.
- **Carga:** una organización con 10.000 pedidos y otra que manda mil, entre cien.

Jira, Meta y Azure reales van aparte, con autorización.
