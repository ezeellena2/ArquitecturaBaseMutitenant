# Soporte · Plan por entregas

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2026-12-16_

**Estado:** en curso · S1 con canales pendientes, S2 integrada en la web y el servidor, S4 en desarrollo. Primer par integrado (#301 y web #122), incluidas la migración sobre Marca, la bandeja de Plataforma, la búsqueda sobre todo el historial y las seis pantallas con sus permisos y ayudas. Jira simulado. Consultas B8a integradas con el Asistente y MCP (#311 y web #129). Se integraron las pruebas de paridad (#334 y web #135) y la revalidación de permisos al entregar la lista y la ficha (#337). Al retirar la lectura durante la consulta, el Asistente y MCP no entregan el resultado nuevo. La revisión del historial previo queda aparte. Por WhatsApp espera a E2. B8b y F7 esperan a E3. Faltan los controles de cierre de S1.

**Quién:** Codex toma S1 por indicación de coordinación. La revisión independiente sigue la [condición de cierre](../../guides/condicion-de-cierre.md).

**Spec:** [Soporte](spec.md) · [Casos de S1](spec-parte-casos.md) · [Canales y preguntas](spec-parte-matriz-y-auditoria.md) · [H1–H9 y X1–X5](spec-parte-contratos-y-pruebas.md) · [Cómo se cierra](spec-parte-cierre.md) · [Diseño](diseno-v3f.md).

## Las entregas

| Entrega | Arranca con |
|---|---|
| S1 · Pedir y ver | N0. Los canales, cada parte de la Base de IA. Carpetas ya dejó el menú en `main` |
| S2 · Conversar | Se autorizó sobre S1 web y servidor. Ambos integrados. B15 espera a los canales. |
| S4 · Parecidos | S2 en `main` |
| S2b · Avisos por WhatsApp | S2 en `main`. La plantilla, solo para después de 24 horas |
| S6 · Fallas automáticas | S2 en `main` |
| S7 · Por el número de la plataforma | S1 y S2b en `main`: tocan el mismo WhatsApp |
| S3 · Video | S1 en `main`. Va después por prioridad |
| S5 · Clasificación | S1 en `main` y conexión general de OpenRouter en Plataforma → Configuración → Integraciones, independiente del Asistente. Soporte no guarda credenciales propias. Cada organización puede usar su clave con permisos, titular, límites y consumo aislados. El ensayo ficticio se imputa a Plataforma, sin reservas ni débitos a organizaciones. Gasto sujeto a autorización. Producción y prepago quedan por decidir. |

Cada entrega pasa por PR en los repositorios que cambia. En S1 se separan las pantallas (K1 a B7, B9 y F1 a F6), las consultas por Asistente y MCP (B8a) y los canales que esperan E2 y E3 (WhatsApp, B8b y F7). S4 y S2b van a la par; S6 y S7, también.

## Forma de trabajo

Primero el contrato (K), con OpenAPI y los tipos del front. Después back y front a la par, con TDD donde hay lógica. **R** marca lo que la revisión mira con lupa: permisos, aislamiento, privacidad y lo que sale a un tercero. Todo se prueba con el Jira simulado: ningún agente toca SOP ni su clave.

**Vale en todas las tareas.** La regla de negocio vive en Domain o en el servicio. Cada método público pasa por `OperationLog` y guarda una sola vez. Un helper lleva un sufijo de la lista cerrada y nunca abre el guardado. Las fechas van en UTC y se muestran completas, en la zona de quien mira. Los textos, en es y en. Cada clase o archivo con lógica dice arriba, en una línea, para qué existe. Cada pantalla anda con teclado y a 320. Cada tarea trae su prueba, su página del manual y su migración, con un `Down` que se niega si hay datos y su ida y vuelta probada. Ninguna prueba se afloja ni sube una línea base: `StorageCrossings.txt` suma solo los cruces de la spec, con su corte.

## S1 · Pedir y ver

**T23 · KAN-811.** AB-406 era el borrador de Soporte. Probar que el error sugerido, adjunto y contexto no se hereden al cambiar de cuenta, acceso, organización o empresa en el mismo navegador, incluso con Atrás o una respuesta tardía.

### Qué se podrá pedir desde Claude u otra IA en S1

Con una conexión MCP de la organización, Claude actúa en nombre de la integración. El rol que le da el Dueño determina qué puede hacer. No hereda los permisos de quien conversa. Este es el alcance previsto en la [matriz de S1](spec-parte-matriz-y-auditoria.md#s1). Cada función se habilita al verificar [su canal](spec-parte-matriz-y-auditoria.md#cuándo-anda-cada-canal).

- **«¿Quién va a leer mi pedido?»** B8a ofrece la ayuda de Soporte. Con `helpdesk.request` también se pueden consultar los topes.
- **«Avisá a Soporte que falla la exportación».** Con `helpdesk.request` se puede crear directamente un pedido compartido a nombre de la integración, sin capturas, y recibir el comprobante y el enlace. B1b prepara el alta y su recibo. Probar el envío por el canal con E3. El enlace exige iniciar sesión y tener acceso al pedido.
- **«¿Qué sigue abierto?» o «¿Cuántos pedidos hubo este mes?»** B8a requiere `helpdesk.readall` para listar, filtrar y agrupar los de la organización. El reporte devuelve hasta 50 filas. Los títulos privados se muestran como «Pedido privado». Este permiso por sí solo no permite crear.

**Límites.** Una integración carece de identidad personal. Por eso no hay «Míos», novedades personales ni alta privada. Sin lectura total tampoco ve el estado de lo que creó. En S1 no abre una ficha individual por MCP. El detalle y las capturas se consultan en la pantalla autorizada para evitar que datos de terceros queden en una conversación. Una credencial de organización no da acceso a Plataforma. Allí el operador usa su propio Asistente. B8c con E4 permite preparar un cambio de topes y confirmarlo en pantalla con segundo factor. Desde Claude queda para P5 con identidad propia y confirmación del operador con segundo factor reciente en cada cambio. Las señales de Jira y la limpieza son automáticas.

En el **Asistente de la app**, la persona puede preguntar por sus pedidos del período vigente y confirmar un alta simple con el botón de F7. Para un pedido privado, largo o con capturas se abre la pantalla. WhatsApp interno requiere vínculo y autorización, E2 para consultar y E3 para enviar. El canal de clientes queda afuera porque Soporte es interno.

**Prueba con dobles (B1b y B8a, SP-10, SP-11, SP-13 y H8).** Probar sin permisos, con cada permiso por separado y con ambos. Verificar oferta y llamada directa, un solo pedido y el mismo comprobante al reintentar y revocación entre consulta y entrega. Con el módulo apagado no se ofrece ni se ejecuta ninguna operación de Soporte. Comprobar también [las exclusiones](spec-parte-matriz-y-auditoria.md#lo-que-queda-afuera-y-por-qué) por nombre.

### Contrato

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| K0 · Hecha · Lo que entró antes | Confirma en `main` cada fila de «Qué verificar al arrancar», si ya está el historial de avisos y la última migración. Lo que difiera va a «Cambios al contrato» | — | Que `alinear-etapas` nombre a Soporte (H9) | — |
| K1 · R · Contrato, permisos y módulo | `HelpdeskFeature.cs` y su contribuidor, apagado de entrada, que sin Jira configurado no declara el módulo. `Permissions.Helpdesk` (`Request`, `ReadAll`), sin que uno incluya al otro, y `PlatformPermissions.Helpdesk.Read`, con sus textos. `Permissions.EveryActiveMember`: una sola función lo suma a lo efectivo de un miembro activo, nunca a lo asignado ni a una integración. La usan `PermissionService` y `DelegationPermissionsResolver`: sin el segundo, quien administra no podría darlo. Queda en `docs/rules/permisos.md`, junto con `HasAnyPermissionAttribute.cs`: un pedido se abre con cualquiera de los dos, y decide D1. `HelpdeskRequestErrors.cs`, contratos HTTP y rutas con 501. Migración: los dos permisos al Dueño y el de Plataforma al operador inicial. Las carpetas nacen con su `AGENTS.md`, su `CLAUDE.md`, su fila en `arbol.md` y su destino en `scripts/tocado/destinos.mjs` | `AssistantFeatureDefinitionContributor.cs`, `BusinessFormEntryController.cs`, `20261212141500_SystemRoleFormRulesPermissions.cs` y `20261209200112_PlatformOperatorIntegrationPermissions.cs` | `AccessDeclarationTests`, `ModuleControllersTests`, `ModuleIsolationTests`, `HarnessTests`, `destinos.test.mjs`, `PermissionInclusionsTests`, `DelegatedAdministrationTests`, `ClosedStageNo501ContractTests` y `RouteIsolationMatrixTests`. En `PermissionAuthorizationTests`: pasan quien no tiene roles y quien tiene uno de una sola empresa; no pasan un suspendido, alguien de otra organización ni una integración sin el permiso. El Inicio de cada uno no cambia | K0 |

### Back

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| B1 · R · El pedido y quién lo ve | `Domain/Helpdesk/` con `HelpdeskRequest` y sus transiciones, `HelpdeskParticipant` y `HelpdeskRequestFile`, ninguna `IAuditable`. `HelpdeskAccessPolicy.cs`, D1 en una función pura. `HelpdeskRequestService.cs` limpia el título y el detalle con `TextNormalizer`, que en un formulario con archivos no corre solo, valida afuera y crea bajo la guarda de la cuenta y el bloqueo de la persona. Ahí cuenta la última hora y descarta una pantalla, una ruta o un código que no son de la app. Ningún pedido muestra esos textos en `ToString()`. `HelpdeskRequestQueryService.cs`, su reader y `HelpdeskRequestIdempotencyContributor.cs`. Si N1 no lo hizo, el reparto completo de N0 y su restricción, en dos migraciones. Su cruce, en `StorageCrossings.txt` | `FormEntrySubmitService.cs`, `FormEntryIdempotencyContributor.cs` y `FormEntryAccessGuard.cs` | SP-01 a SP-04 y SP-10 con dos copias, y la auditoría sin rastro de un privado. `DataClassificationTests`, `StorageLocationTests`, `SortIndexTests`, `SearchIndexTests`, `ConstantQueryRouteInventoryTests`, `GrowingCollectionContractTests` y un caso en `SensitiveToStringLoggingTests`. La lista hace las mismas consultas con 10 filas y con 100 | K1 y N0 |
| B1b · R · Abrir por MCP | `HelpdeskActionSource.cs` con `helpdesk.create@1`, su escenario en `TestFeatures/AssistantActions/` y `HelpdeskMcpWriter.cs`, como los escribe hoy cualquier módulo: deja el recibo en la transacción del alta y una entrada de auditoría sin título ni texto. El chat todavía no la ofrece | `FormCatalogMcpWriter.cs` y `OrganizationUserActionSource.cs` | SP-10 por MCP. `CapabilityCoverageTests`, `AssistantActionDeclarationTests` y `McpDocumentationTests` | B1 |
| B2 · R · Capturas | `HelpdeskFileUseContributor.cs`, la ruta de la captura y `HelpdeskUploadSlotAttribute.cs`: toma lugar antes de leer el cuerpo, con `[RequestSizeLimit]` según los máximos, mira el tope por hora antes de abrir las capturas y las limpia de a una. Activar la limpieza compartida de `FileIntake.cs` con `ImageSanitization`, como para el [logo de Marca](../plan-de-desarrollo.md#seis-desarrollos-en-tandas). Aceptar solo PNG y JPEG en Soporte. Acotar la espera del turno. En usos del núcleo que convierten WebP a PNG deben coincidir nombre, tipo y contenido | `FormsFileUseContributor.cs` y `FormsEntryUploadSlotAttribute.cs` | SP-09, con la tanda de imágenes enormes. `RequestBodyLimitTests`. En `FileIntakeTests`, una foto girada y con ubicación entra derecha y sin ella, y un uso que no lo pide queda igual | B1 |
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

**Listas de pedidos · decisión del 29/12.** En «Míos» y «De todos» se ven primero los más nuevos. «Ver más» continúa por fecha e identificador sin repetir filas. Se cuenta hasta 1.001 coincidencias para mostrar el total hasta 1.000 y «más de 1.000» después. La búsqueda se hace en el servidor sobre todo el historial autorizado. La bandeja de Plataforma aplica la misma continuidad con su permiso individual y mantiene los cinco órdenes seleccionables. Los contadores de abiertos y pendientes respetan los filtros. No se usa el tope del contador como límite de lectura.

### Front

En `src/modules/helpdesk/`.

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| F1 · Módulo y contrato | La carpeta con sus punteros y su fila en `arbol.md`, `registration.ts` en `moduleComposition.ts`, `paths.ts` (`/org/soporte` y `/plataforma/soporte`), los clientes y los textos. Un lugar nuevo al pie del menú, sobre Administración: `placement` en `shared/modules/types.ts` y `Sidebar.tsx`; en el teléfono, en «Más» | `modules/integrations/` | `harness.test.ts`, `npm run tamano` y Zod estricto contra los ejemplos. El menú con y sin módulo y con un panel abierto, en las cuatro marcas | K1. El menú, Carpetas |
| F2 · R · La lista y un pedido | `HelpdeskPage.tsx` con «Míos / De todos», «Ver más», filtros en la dirección y aviso en vivo (`liveNotices.ts`), y `RequestPanel.tsx`. «Estado» suma «Abiertos», y «De todos», la fecha y la persona | La lista de Usuarios, el panel de Documentos recibidos y `SegmentedControl.tsx` | SP-02 a SP-04 y SP-07 desde la pantalla: vacío inicial y tras volver, enlace directo, 403, 404, cambio de organización, teclado y 320 px | F1 |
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
| [SP-11](spec-parte-casos.md#aceptación-de-contrato) | B1b, B7, B8a, B9, F1 |
| [SP-12](spec-parte-casos.md#aceptación-de-contrato) | F4 |
| [SP-13](spec-parte-casos.md#aceptación-de-contrato) | B8a |
| [SP-14](spec-parte-casos.md#aceptación-de-contrato) | B8b, F7 |
| [SP-15](spec-parte-casos.md#aceptación-de-contrato) | B5, B6, B7 |

De la [parte de lo que sigue](spec-parte-contratos-y-pruebas.md#controles-previos), S1 cumple H1 y H2 (B6), H3 (B1, B6, B8b y F2), H8 (K1, B1b y B8a), H9 (K0), X1 (B1), X4 (B6) y X5 (B5).

### Si algo se demora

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

**Conversación integrada.** Se conserva el turno de S1 por pedido y el cliente HTTP existente, sin otro proceso ni sondeo. La [conversación](spec-parte-contratos-y-pruebas.md#conversar--s2) reutiliza la autorización de S1. Esquema, migración y contrato generado juntos después de H1, antes de W2. F8 y F9 parten de [V3F](diseno-v3f.md#sirven-como-están). En la copia de servidor pasaron los controles dirigidos de conversación, respuesta, confirmación, novedades y borrado de cerrados. El diseño de B14 para computadora y teléfono fue aprobado el 31/12. La [intervención](spec-parte-contratos-y-pruebas.md#intervención-en-la-bandeja) pertenece al gestor de Soporte de Plataforma. Falta comprobar el conjunto con la web y los canales de B15.

**J1 · Conexión de Plataforma con Jira.** Aprobada el 30/12 en Plataforma → Configuración → Integraciones → Jira. Una cuenta técnica para toda la instalación, incluso sin Soporte. Desde `/api/platform/settings/integrations/jira`, el operador con `platform.settings.manage` consulta el estado, prueba el sitio y su cuenta sin escribir con `POST /test` y confirma con `PUT` usando la prueba propia, versión, motivo y segundo factor. La clave solo entra al probar, se protege en el servidor y nunca vuelve. Si falla una renovación, sigue la anterior. El servidor controla la vigencia después de tomar el bloqueo y rechaza claves o comprobantes en el motivo. Al recuperar una clave ilegible registra solo el motivo fijo de recuperación. Soporte consume la conexión y comprueba SOP, tipos de pedido, permisos e informante. Sin sesión personal ni edición de archivos. Probar con dobles desde una instalación vacía, al renovar y tras reiniciar, sin repetir pendientes ni tocar Jira.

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

**S4 en curso.** S2 integrada en servidor y web (#336 y web #139, #131 y #132). El recorrido con Jira simulado pasó los siete pasos. El 404 por retiro se comprobó con una consulta independiente. B14 queda fuera. Se conserva el orden de esquema después de W2.

**B16 y B17.** Con Soporte activo y `helpdesk.request`, la búsqueda del [contrato](spec-parte-contratos-y-pruebas.md#parecidos--s4) devuelve hasta tres coincidencias con id, número opcional, título y estado. La ficha decide `can.join`. Sumarse exige versión y clave de idempotencia y devuelve el mensaje aceptado. Verificar el envío simulado sin nota, con nota y con varios renglones, incluido el acuse perdido. `IsJoin` distingue la adhesión sin deducirla del texto. Las filas y escrituras anteriores quedan en falso. El [primer despliegue](../../despliegue/jira.md#cómo-habilitar-adhesiones-entre-versiones) solo lee adhesiones. Probar `can.join=false`, rechazo directo sin efecto y, en el despliegue siguiente, el acuse perdido entre copias compatibles. La reversión se niega si hay adhesiones. En «Míos» se incluyen los pedidos seguidos durante el período actual. Se parte de las novedades vigentes al sumarse, sin convertir al participante en autor. Comprobar aislamiento, reingreso, revocación y cierre concurrente con dos organizaciones. Las [vistas 11 y 12](diseno-v3f.md#11--pedidos-parecidos) conservan el borrador.

**B16 y aislamiento.** `HelpdeskSimilarSearch` agrega dos índices sin cambiar columnas. Con las políticas de aislamiento activas, PostgreSQL puede filtrar el texto después de seleccionar los compartidos abiertos de la organización. Si todos cumplen las condiciones puede leerlos todos. `HelpdeskSimilarMigrationTests` distingue el control de la expresión GIN en una copia temporal del acceso con aislamiento y verifica la reversión.

**Canales y retiro.** La [matriz](spec-parte-matriz-y-auditoria.md) reserva la sugerencia y adhesión a la persona, en la web y después en la tarjeta del Asistente con confirmación. Sin alta automática, WhatsApp ni credencial técnica de MCP. Si se apaga o quita Soporte desaparecen ambas operaciones, también por llamada directa. Se reutilizan el turno, la relectura de permisos y las novedades de S2. No se abre un canal adicional.

| Tarea | Qué hace | Prueba |
|---|---|---|
| B16 · S4 · Buscar parecidos | `HelpdeskSimilarReader.cs` con índice GIN y un índice parcial por organización para los candidatos visibles, hasta tres | Acentos y comienzos de palabra. Un privado nunca aparece. Lo buscado va en el cuerpo y no queda en los logs |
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

**K3 · Video.** Solo para la persona que pide desde la web. El servidor emite una reserva por 30 minutos y confirma cada parte de hasta 4 MiB. Se recupera una carga terminada con la misma cuenta y período. Solo al enviar el pedido se consume la reserva y se transfiere el archivo saneado. La bandeja abre el video con sesión vigente y comprobante de hasta cinco minutos, sin identificadores de almacén en el enlace. El retiro de Soporte mantiene la limpieza de Archivos.

**B24 · Quitar ubicación.** El inspector común reconoce MP4 pero no quita los metadatos. `LocalVideoSanitizer` usa [FFmpeg](https://ffmpeg.org/ffmpeg.html) y [FFprobe](https://ffmpeg.org/ffprobe.html) por ruta local de confianza. Reconstruye imagen y audio, descarta otras pistas, capítulos y metadatos de origen, comprueba formato y duración, y recién entonces entrega al puerto común. Cuesta CPU y espacio temporal. Copiar las pistas sin recodificar podría conservar datos de la cámara. `LocalVideoSanitizerTests` prueba un MP4 ficticio con ubicación. Si falta el procesador, la limpieza falla o no se puede acotar, no ofrecer la carga o rechazarla. Antes del montaje comprobar herramientas, aislamiento y limpieza de temporales en el destino.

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

### Cambios al contrato

- **K0 · 28/12.** N0 ya aporta el período por `IMemberReader.FindByUserIdAsync`. Suspender lo conserva, salir lo cierra y al volver se genera otro. La API no lo expone. El reparto inicial y el índice están en la base. `AssistantMembershipEndParticipant` limpia las conversaciones. N1 aún no aportó la restricción. Antes de B1 comprobar si ya la agregó y evitar duplicarla. La última migración observada es `20261228190749_PersonalDataExports`. Marca entra primero.
- **F5 · Enlace directo.** El detalle autorizado de Plataforma devuelve la organización, el estado de entrega y el enlace a Jira aunque el pedido no esté en la página visible. La ficha de Organización no recibe esos datos internos.
- **K1 · Conexión con el servidor.** Las doce operaciones de S1 deben tener implementación, sin excepciones temporales de 501. Las pruebas comprueban cada permiso con el módulo instalado y las rutas ocultas con el módulo apagado.
- **K1 y F1.** Se conservan los tres 503 de [almacenamiento](../almacenamiento/10-almacenamiento-hibrido/plan.md) y la forma de los avisos en vivo. Carpetas ya aporta el marco y el menú. Módulos ya ofrece el catálogo. Declarar `helpdesk` con sus propios recursos de nombre y descripción.
- **F3 y F4.** El punto de entrada del front es `useHelpdesk().openRequest()`. Sin error abre el mismo formulario encima de la pantalla, sin código ni envío automático. El marco aporta la pantalla registrada, nunca los valores de lo que se estaba cargando. Solo se ofrece con el módulo activo, permiso vigente y sin otro diálogo. Al cancelar o enviar se conservan el trabajo y el foco de origen. SP-12 cubre ambos caminos.
- **B4 y B6.** Declarar en los paneles el turno por organización `helpdesk.sync-requests` y el trabajo programado `helpdesk.daily`. S1 no agrega recordatorios personales ni otra programación de demoras. Se mantiene el aviso operativo de B4 tras una hora sin pasar a la bandeja.
- **Canales.** Ya existen `Exposure`, `Routes`, `Screen`, recursos del módulo y `ConfirmIn`. MCP aún usa `IMcpActionWriter`. Esperar al escritor común y al enrutamiento de WhatsApp para las pruebas de E2 y E3. La [0068](../../decisions/0068-acciones-del-asistente.md) ya admite preparar el cambio de Plataforma y confirmar en pantalla. Verificarlo con E4. Medir en español e inglés con `AssistantTurnRoomTests` al incorporar herramientas, sin ampliar el tope.
- **Jira.** Usar el simulador. Verificar tipos Error y Tarea, firma y filtro por etiqueta en SOP solo cuando se autorice el acceso real.

## Verificación de la etapa soporte

Sobre una copia del corte, con el Jira simulado, tres personas, dos organizaciones y una cuenta en las dos.

- **E2E real:** `scripts/test-e2e-real-soporte.mjs` del front, con los casos de la entrega.
- **Recorrido:** `scripts/recorrido-usuario-soporte.mjs`, a 1440 y 390. Intenta romperlo: doble envío, dos pestañas, permiso quitado con el panel abierto, volver a entrar y un corte a mitad de una captura.
- **Galería:** los tableros según [diseño](diseno-v3f.md#qué-tablero-manda-hoy), en las cuatro marcas, los dos idiomas y a 320.
- **Preguntas:** las de la [parte de canales](spec-parte-matriz-y-auditoria.md#las-preguntas), por los tres canales y sin el permiso.
- **Carga:** una organización con 10.000 pedidos y otra que manda mil, entre cien.

Jira, Meta y Azure reales van aparte, con autorización.


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../rules/documentacion.md) | Sí | J1-estado · Administrar una única conexión desde Plataforma. F3-alta · Pedir ayuda como miembro y seguir el estado desde F2 | FormEntrySubmitService.cs | SP-01 y SP-07. Un pedido y su último estado. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskRequestService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskRequestPersistenceTests.cs · Alta privada, apertura autorizada y reintento sin segundo pedido en PostgreSQL. |
| ★ [Qué queda afuera](../../rules/capas-y-flujo.md) | No | S1 no incluye atención al público, conversación de S2 ni video de S3. |  |  | Revisado · El alta de S1 es de organización y no incorpora conversación ni video. |
| ★ [Qué puede fallar](../../rules/result-y-errores.md) | Sí | B5-corte · Conservar el pedido ante un corte de Jira | WhatsAppMetaGraphClient.cs | SP-05 y SP-06. Recuperar el vínculo sin duplicar el ticket. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskConversationDeliveryStep.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskConversationDeliveryTests.cs · Tras perder el acuse y recibir un 404, al recuperar el acceso se reconoció el comentario original sin repetirlo. |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../rules/modulos.md) | Sí | J1-nucleo · La conexión es del núcleo y Soporte consume el puerto. K1-modulo · Registrar helpdesk como módulo opcional de organización | FormsFeatureDefinitionContributor.cs | ModuleControllersTests. Sin configurar Jira no se ofrece. | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Platform/JiraConnectionService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformJiraConnectionTests.cs · Sin credencial previa se pudo configurar Jira con Soporte ausente. Con Soporte instalado el pedido pendiente llegó una sola vez después de rotar la clave y reiniciar. |
| ★ [Se quita sin romper nada](../../rules/modulos.md) | Sí | J1-retiro · Al quitar Soporte permanecen la conexión y su administración, sin envíos de pedidos. B9-retiro · Desconectar el módulo y sus entradas de menú. B16 y B17 · Al apagar Soporte desaparecen las sugerencias y la adhesión incluso por llamada directa. | ModuleIsolationTests.cs | Retirar Soporte y compilar ambos repositorios. En Claude y el Asistente desaparecen sus consultas y acciones. Rechazar la llamada por nombre y bloquear la entrega ya iniciada. Los demás módulos siguen disponibles. |  |
| ★ [A quién necesita y quién lo necesita](../../rules/modulos.md) | Sí | K1-puertos · Consumir membresía, archivos y cola por el núcleo | IModuleActivationObserver.cs | ModuleIsolationTests. El núcleo sigue sin referencias al módulo. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/HelpdeskModule.cs · docs/guides/quitar-soporte.md · Con Soporte fuera del código compiló la solución y se mantuvieron las 482 rutas restantes. |
| ☆ [Se prende por organización](../../rules/modulos-habilitados.md) | Sí | B7-activar · Reanudar por organización al activar | FormsModuleActivationObserver.cs | SP-11. Apagar solo en A. En Claude y el Asistente comprobar que Soporte desaparece, falla la llamada directa y se corta la entrega en curso. B sigue operando. Al reactivar A no hay duplicados. |  |
| ☆ [Podría separarse como servicio](../../rules/capas-y-flujo.md) | No | S1 se instala con la aplicación. La cola propia separa la espera del proveedor. |  |  | Revisado · Se compila con la aplicación. La cola separa el tiempo de entrega al proveedor. |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../rules/multitenancy.md) | Sí | B1-datos · Guardar el pedido en la organización y solo la proyección de B4 en Plataforma | FormEntryAccessGuard.cs | SP-03 y SP-08. Otra organización recibe 404. La central no guarda el detalle. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/PlatformHelpdeskDetailService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskInboxTests.cs · La bandeja central conserva la referencia. Abrir el detalle consulta la organización y el acceso ajeno recibe 404. |
| ★ [Permisos](../../rules/permisos.md) | Sí | B25 · Autorizar cada tramo por cuenta, sesión y período. Registrar la lectura de Plataforma. K2 · Con B13 validar lectura y acuse por período, revocación y borrado sin revelar privados. K1-permisos · Separar pedir, leer todos y consultar desde Plataforma. B17 · Solo cuenta y período vigentes con permiso para pedir. Ser seguidor no permite confirmar. | PermissionService.cs | PermissionAuthorizationTests. Miembro activo sin rol puede pedir. Suspensión o integración sin permiso impiden hacerlo. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/PlatformHelpdeskAccessGuard.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskInboxTests.cs · Se rechazó al operador sin permiso individual. HelpdeskMcpTests rechazó la credencial sin permiso. |
| ★ [Base y migración, con dos versiones a la vez](../../rules/persistencia-ef.md) | Sí | B10 · Persistir hechos y mensajes por organización. H5 impide adelantar la lectura. B1-base · Revisar el reparto y restricción de N0 tras Marca y N1. Leer el tipo de aviso antes de emitirlo. B16 · Índice GIN por título y detalle tras W2. | 20261227200525_MembershipPeriodBackfill.cs | Comparar modelo y snapshot, probar ida y vuelta sin pérdida y convivencia con módulo apagado. | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/20261230155208_HelpdeskConversationAndPlatformJira.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskConversationMigrationTests.cs · Modelo sin diferencias sobre H1. La validación del plazo se aplicó por separado. La reversión con conexión guardada se rechazó sin perderla. |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../rules/datos-personales.md) | Sí | B24 · Desvincular la reserva al salir y borrar temporales. B7-baja · Excluir pedidos, videos y capturas de la exportación personal. Quitar autor en baja y separar períodos al volver | PersonalDataExportSource.cs | SP-04 y SP-15. Sin privados anteriores y con borrado al vencer. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskRetentionBatchService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskRetentionTests.cs · La pausa conservó capturas, la reanudación respetó plazos y la baja conservó los archivos de la organización. |
| ★ [Auditoría](../../rules/auditoria.md) | Sí | J1-auditoria · Auditar operador, fecha y motivo al confirmar sin registrar secretos. B4-auditoria · Registrar cada apertura del operador sin texto privado | PlatformActionGuard.cs | SP-08. Un pedido y dos capturas dejan tres eventos sin título. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/PlatformHelpdeskDetailService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskInboxTests.cs · Detalle privado y dos capturas dejaron tres registros sin el título. |
| ★ [Crecimiento e históricos a diez años](../../rules/ciclo-de-vida.md) | Sí | B24-ventana · Ventana de reservas hasta 24 h tras vencer y barrido diario. A 100 cargas completas/día de 100 MiB se agregan hasta 2.500 partes y 9,77 GiB de originales por día sin reemplazos. El video vinculado vence con el pedido. B14 · Crecimiento ilimitado. Supuesto de prueba con índices, 1.000 pedidos/día de 4 KiB y su proyección de 1 KiB, 300 eventos de acceso y decisión/día de 2 KiB. Intervenir actualiza la revisión, sin nuevos adjuntos · Escala 10 años antes de purga, 3,65 M de pedidos y otras tantas fichas, 1,095 M de eventos, unos 19,5 GiB por copia · Operación releer pedido, vínculo y versión por clave, sin recorrer el hilo · Historia auditoría por rango, nunca reconstruir la bandeja desde eventos · Índices TenantId e Id en pedido, Id en ficha, OccurredAtUtc e Id en seguridad · Retención H01 y R04, conciliar proyección antes de purgar por política. R05, conservar auditoría sin purga general · Aislamiento gestor, alcance de organización y RLS | HelpdeskInboxRepository.cs | Volumen R04/R05 con esa carga, 90 % en una organización y pico de diez veces la media. Medir bytes e índices en PostgreSQL, verificar consultas acotadas por decisión sin degradar al vecino y recuperar por lote sin duplicar |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../rules/validacion.md) | Sí | B1-validar · Normalizar el texto y validar el origen en servidor | FormEntrySubmitService.cs | Descartar ruta o código inventados. Un título inválido da error de campo y conserva el borrador. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskRequestService.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Helpdesk/CreateHelpdeskRequestValidatorTests.cs · Las validaciones de pedidos y de capturas rechazaron contenido inválido antes del alta. |
| ★ [Dos personas a la vez y no repetir](../../rules/concurrencia.md) | Sí | B1-repeticion · Guardar una vez con clave y bloqueo de persona. B17 · Versión leída, bloqueo del pedido y referencia durable de la respuesta. | FormEntryIdempotencyContributor.cs | SP-01 y SP-10 con dos copias. Sin duplicados ni exceso de cupo. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskRequestService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskRequestPersistenceTests.cs · Dos copias, con y sin reserva de carga compartida, consumieron una sola vez el último lugar. |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../rules/fechas-y-zonas.md) | Sí | F2-fechas · Mostrar fechas completas en la zona de la persona. No se piden montos, teléfono ni datos fiscales | DisplayFormatter.cs | Cambiar zona e idioma. F2 y F5 muestran el mismo instante. |  |
| ☆ [Límites que se cambian en pantalla](../../rules/validacion.md) | Sí | B3-topes · Editar los cinco topes con versión, motivo y segundo factor en F6 | PlatformFormSettingsPage.tsx | HelpdeskSettingsTests. 403 sin segundo factor, 409 con versión vieja. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskSettingsService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskSettingsPersistenceTests.cs · Una versión vieja dio conflicto y el valor actualizado llegó a la otra copia. Sin segundo factor reciente se rechazó el cambio. |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../rules/documentacion.md) | Sí | J1-diseno · Alta, prueba, renovación y rechazo aprobados para computadora y celular, dentro de Integraciones. F1-diseno · Seguir los tableros aprobados de S1 y sus variantes móviles. F10 · Vistas aprobadas 11 y 12, conservar el borrador al comparar. | diseno-v3f.md | Comparar lista, alta, detalle y bandeja con sus pares y estados. |  |
| ★ [Textos y traducciones](../../rules/textos-y-traducciones.md) | Sí | F1-textos · Usar recursos del módulo en español e inglés | FormsFeatureDefinitionContributor.cs | ResourceParityTests y recorrido en ambos idiomas sin claves a la vista. |  |
| ★ [Paginado, búsqueda y filtros](../../rules/paginado-y-busqueda.md) | Sí | F2-filtros · Usar cursor en servidor y conservar filtros en la dirección. B16 · Hasta tres abiertos compartidos, antes del límite filtrar por organización y ordenar por relevancia. | useCursorList.ts y LoadMore.tsx | SP-02 y SP-04. Probar 1.000 y 1.001, empates de fecha, alta durante el recorrido y búsqueda de un pedido anterior. Ningún total revela pedidos ajenos. | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Helpdesk/Persistence/Readers/PlatformHelpdeskReader.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskInboxTests.cs · 1.000 exactos y total acotado con 1.001. Se encontró y abrió el más antiguo. Seis órdenes completos con empates, sin repeticiones. |
| ★ [Celular y accesibilidad](../../rules/tests.md) | Sí | F4-foco · Abrir el formulario sin navegar ni perder lo escrito | EntryPanel.tsx | SP-12 a 320 y con teclado. Escape devuelve el foco y conserva el trabajo. |  |
| ☆ [Marca](../../rules/integrarse-con-lo-comun.md) | Sí | F1-marca · Respetar las cuatro marcas del diseño | SegmentedControl.tsx | Comparar listas y paneles con las cuatro marcas sin recortes. | Hecho · front/src/modules/helpdesk/pages/PlatformHelpdeskPage.tsx · Prueba local de panel y móvil con las cuatro marcas en Chromium. |
| ☆ [Inicio](../../rules/integrarse-con-lo-comun.md) | No | La entrada va al pie del menú y en Más. El permiso efectivo no cambia el Inicio elegido por los roles asignados. |  |  | Revisado · El acceso está en el menú. No se cambió la selección de la pantalla inicial. |
| ☆ [Ver cambios sin recargar](../../rules/concurrencia.md) | Sí | B6-vivo · Releer por revisión con permisos vigentes | AssistantLiveNoticeGuard.cs | SP-07. Señales repetidas o tardías no atrasan la vista. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskLiveNoticeGuard.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskLiveNoticeTests.cs · Solo el autor vigente y quienes leen todos recibieron la señal del privado. Las señales repetidas se agruparon. |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../rules/integrarse-con-lo-comun.md) | Sí | B13 · Campana vigente por episodio. H5 y D4, sin duplicados ni entrega tras perder el permiso. B4-aviso · Avisar a Plataforma tras una hora sin pasar a Jira. Sin título ni otra entrada en Para resolver | AccountRecoveryReader.cs | SP-05 y SP-08. Solo el operador autorizado ve la demora. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskDeliveryNotificationSource.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskDeliveryNotificationTests.cs · La consulta acotada solo devuelve identificadores y fechas de pedidos demorados sin vincular. |
| ☆ [Correo](../../rules/emails.md) | No | La especificación excluye el correo para avisos de Soporte. |  |  | Revisado · Esta entrega conserva los avisos dentro de la aplicación. |
| ☆ [WhatsApp](../../rules/integrarse-con-lo-comun.md) | Después | B18 · Avisos salientes de S2b con preferencias de B19 y sin repetir el episodio. |  |  | Derivado · B18 |
| ☆ [Recordatorios y demoras](../../rules/trabajos-de-fondo.md) | No | S1 solo señala la demora operativa de B4. No crea recordatorios ni otro calendario. |  |  | Revisado · Se avisa al operador de una entrega pendiente. No hay un calendario personal. |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../rules/capas-y-flujo.md) | Sí | B8a-leer · Ofrecer consultas por acceso y período. Medir el contexto en español e inglés | FormReadSource.cs | SP-13. Revocar impide entregar datos. AssistantTurnRoomTests con y sin Soporte respeta el tope en ambos idiomas. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskReadSource.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/AssistantTurnRoomTests.Helpdesk.cs · El tope común se conserva en español e inglés. |
| ★ [Pedir que lo haga](../../rules/capas-y-flujo.md) | Sí | B8b-pedir · Proponer el envío y confirmar con botón en F7 | useAssistantProposal.ts | SP-14. Un sí escrito no envía. Doble clic crea uno. Privado abre la pantalla. |  |
| ★ [Ícono en la pantalla](../../rules/capas-y-flujo.md) | Sí | B8a-icono · Registrar las seis pantallas y releer el detalle autorizado | AssistantScreenContextTests.cs | SP-13. Cambiar de organización no arrastra el pedido abierto. |  |
| ★ [Ayuda](../../rules/documentacion.md) | Sí | B8a-ayuda · Publicar cuatro artículos en ambos idiomas | spec-parte-matriz-y-auditoria.md | Comprobar pedidos, alta, bandeja y topes según acceso, sin enlaces ajenos. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskScreenSource.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/HelpdeskChannelHelpTests.cs · Ayuda de seguimiento según acceso y módulo en español e inglés. |
| ★ [MCP](../../rules/api-http.md) | Sí | B1b-mcp · `helpdesk.create@1` con `helpdesk.request` y recibo. B8a declara [nombres, versiones y permisos](spec-parte-matriz-y-auditoria.md#lo-que-se-declara) para consultas y reportes | FormCatalogMcpWriter.cs | SP-10, SP-11, SP-13 y H8. Separar alta y lectura total, probar revocación y denegar lo personal. | Hecho · src/ArquitecturaBaseMultitenant.Api/Modules/Helpdesk/HelpdeskMcpWriter.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskMcpTests.cs · Solo la credencial autorizada creó un pedido compartido. El reintento devolvió el mismo comprobante. Con HelpdeskMcpReadTests se verificaron por separado topes, lista, reporte, ausencia del módulo y denegación directa de consultas personales. |
| ☆ [Por WhatsApp](../../rules/permisos.md) | Sí | B8b-canal · Esperar E2 y E3 para el canal vinculado y autorizado | OrganizationUserActionSource.cs | SP-13 y SP-14 con dobles. Sin vínculo o permiso no se entrega ni se guarda. |  |
| ☆ [Reportes](../../rules/paginado-y-busqueda.md) | Sí | B8a-reporte · Contar por filtros con helpdesk.readall | FormCatalogDatasetSource.cs | SP-13. Coincide con la pantalla y sin permiso no hay totales. | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Helpdesk/Persistence/Readers/HelpdeskRequestDatasetSource.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskRequestDatasetTests.cs · Aislamiento, baja, agrupación y tope después del conteo. HelpdeskMcpReadTests comparó el total con la pantalla y el permiso de lectura total. |
| ★ [Usarlo desde Claude u otra IA](../../rules/integrarse-con-lo-comun.md) | Sí | B24-canal · Solo web por privacidad y consentimiento del dispositivo. [Matriz](spec-parte-matriz-y-auditoria.md#s2-a-s7). J1-canales · Estado, prueba y guardado solo en la web de Plataforma por credenciales y segundo factor. La IA orienta sin leer secretos. B15 · [Operaciones de S2](spec-parte-matriz-y-auditoria.md#s2-a-s7). La consulta no marca leído. Probar H5 y D4 incluso al retirar el módulo. B8a-vista · [Alcance en S1](#qué-se-podrá-pedir-desde-claude-u-otra-ia-en-s1) y [vista por operación e identidad](spec-parte-matriz-y-auditoria.md#s1). B16/B17 · [Canales y retiro](#s4-s2b-s6-s7-s3-y-s5). La tarjeta personal espera B8b/F7 y el acceso por WhatsApp espera E2 y E3. | AssistantActionCard.tsx | SP-10, SP-11 y SP-13. En web, Asistente y Claude comparar permisos, resultado, errores, efecto único y auditoría con identidad equivalente. Verificar las denegaciones incluso sin vista. |  |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../rules/rabbitmq.md) | Sí | B4-cola · Registrar helpdesk.sync-requests y un turno por organización | FormActionTurnWriter.cs | SP-05 y SP-06. La espera no frena otra organización ni duplica efectos. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskSyncService.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Helpdesk/HelpdeskSyncServiceTests.cs · Desactivar durante el último paso conservó el turno. La reactivación recuperó el pedido. |
| ☆ [Hangfire](../../rules/trabajos-de-fondo.md) | Sí | B6-diario · Programar helpdesk.daily para releer antes de limpiar con B7 | NotificationReadCleanupJob.cs | SP-07 y SP-15. Una señal perdida se recupera y un pendiente de relectura se conserva según plazo. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskReconcileService.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Helpdesk/HelpdeskReconcileTests.cs · La relectura incompleta conserva cierres vinculados. La limpieza esperó a que terminara el mantenimiento. |
| ☆ [Caché en Redis](../../rules/cache.md) | No | Los pedidos privados se releen con permiso vigente y no-store. No se agrega caché propia. |  |  | Revisado · El detalle se relee con permiso vigente. El lugar de carga compartido no almacena el contenido. |
| ☆ [Cuotas](../../rules/cuotas.md) | Sí | B2-cuota · Limitar antes de abrir capturas y aplicar el perfil de IP a la señal de Jira | WhatsAppWebhookController.cs | SP-09 y SP-10. Saturación sin abrir archivos y 429 al exceder la cuota de la señal. | Hecho · src/ArquitecturaBaseMultitenant.Api/Modules/Helpdesk/Controllers/BusinessHelpdeskController.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskRequestPersistenceTests.cs · Treinta subidas con el lugar ocupado recibieron 429. Se conservó lugar para otra organización. |
| ☆ [Archivos](../../rules/archivos.md) | Sí | B24-archivo · Descartar partes abandonadas y retirar metadatos antes de vincular. B2-imagen · Usar StoredFiles, limitar la espera y hacer coincidir extensión y formato tras limpiar | FormsFileUseContributor.cs | SP-09 rechaza WebP en Soporte. FileIntakeTests verifica el nombre PNG al convertir en el núcleo. Espera acotada sin perder el texto. | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Files/LocalVideoSanitizer.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Files/LocalVideoSanitizerTests.Resume.cs · H6 reanudó al 64 % sin conservar ubicación. HelpdeskVideoRetentionTests conservó el video vinculado al limpiar las reservas vencidas. |
| ☆ [Formularios](../../rules/integrarse-con-lo-comun.md) | No | El pedido tiene su propio contrato. Reutiliza el control de carga sin depender del módulo Formularios. |  |  | Revisado · El pedido usa su propio contrato y la carga común de archivos. |
| ★ [Paneles de Plataforma, si hay trabajos](../../rules/trabajos-de-fondo.md) | Sí | B4-paneles · Declarar el turno, los pendientes y el trabajo diario de B6 en los paneles | StoredFileBacklogReader.cs | BackgroundCatalogTests. Figuran ambos trabajos y se distingue una entrega trabada. |  |
| ★ [Registros](../../rules/logs.md) | Sí | J1-logs · Excluir código, clave y dirección completa de los registros. B5-logs · Correlacionar sin títulos, textos, respuestas externas ni secretos | FormActionModuleGuard.cs | SensitiveToStringLoggingTests y SP-06. El corte no expone contenido en registros. | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Helpdesk/JiraTicketClient.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/JiraTicketClientTests.cs · Una respuesta perdida no expuso el texto de la excepción ni provocó otro envío. |
| ★ [Volumen y varias copias](../../rules/rendimiento.md) | Sí | B1-volumen · Filtrar antes de contar y repartir el trabajo de B4 entre organizaciones | FormEntryAccessGuard.cs | Comparar consultas con 10 y 100 filas. Probar 10.000 pedidos y otra organización con mil sin bloqueo. |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../rules/capas-y-flujo.md) | Sí | K1-capas · Separar contrato HTTP, servicio, persistencia y cliente externo | BusinessFormEntryController.cs | Pruebas de arquitectura sin acceso a infraestructura desde el dominio. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/HelpdeskModule.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/ModuleIsolationTests.cs · Compilar y ejecutar el catálogo sin el módulo conservó el resto de las rutas y las dependencias. |
| ★ [SOLID y responsabilidades](../../rules/capas-y-flujo.md) | Sí | B4-servicios · Separar bandeja, entrega y relectura detrás del turno | FormActionTurnWriter.cs | TransactionBoundaryTests. Cada paso guarda una vez y Jira espera fuera de la transacción. | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskDeliveryService.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Helpdesk/TransactionBoundaryTests.Helpdesk.cs · TransactionBoundaryTests y la pérdida de acuse pasaron con la llamada externa entre las transacciones. |
| ★ [Patrones y piezas que ya existen](../../rules/duplicacion.md) | Sí | B1-reglas · Aplicar D1 en lista, detalle, archivos y canales | FormEntryAccessGuard.cs | HelpdeskAccessPolicyTests y SP-02 a SP-04. SP-13 respeta los mismos accesos. |  |
| ★ [Inyección de dependencias](../../rules/capas-y-flujo.md) | Sí | K1-registro · Registrar servicios y recursos por el módulo | AssistantFeatureDefinitionContributor.cs | Arrancar con y sin módulo. Sin Soporte siguen resolviéndose los servicios comunes. | Hecho · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskAvailabilityTests.cs · La API arrancó con y sin Soporte. Se validaron el catálogo y los trabajos tras retirar el módulo. |
| ☆ [Librería antes que código propio](../../rules/duplicacion.md) | Sí | B2-reuso · Usar la limpieza de imágenes del núcleo y su biblioteca actual | FileIntake.cs | SP-09. Foto orientada sin metadatos y rechazo de ejecutable renombrado. |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../rules/tests.md) | Sí | J1-pruebas · Ensayar permisos, rotación concurrente, reinicio y continuidad de la cola sin duplicar. F4-aislamiento · Probar el cambio de cuenta, acceso, organización o empresa en el mismo navegador | spec-parte-casos.md | H6. HelpdeskVideoJourneyTests y HelpdeskVideoRetentionTests cubren acceso y vencimiento. T23 y SP-12. Atrás y respuestas tardías no recuperan error, adjunto ni borrador de otro contexto. | Hecho · front/src/modules/helpdesk/components/ReportProblem.tsx · front/src/modules/helpdesk/ReportProblem.test.tsx · La revocación descartó el informe. La bandeja retira captura, enlace y totales al perder el permiso. |
| ★ [Manual y documentación](../../rules/documentacion.md) | Sí | J1-manual · Guía de Configuración de Plataforma y prueba sin conexión previa. B9-manual · Publicar ficha, privacidad, retiro y guías con capturas y Para probar | docs/features/mcp.md | Revisar impacto, enlaces y denegaciones. El manual distingue lo enviado a Jira de lo guardado acá. | Hecho · docs/features/soporte.md · scripts/docs-site/build.test.mjs · Sitio generado y validado sin enlaces rotos. Cuatro capturas de la aplicación con datos simulados y pruebas de denegación en las guías. |
| ★ [Qué se le muestra a Ezequiel](../../rules/tests.md) | Sí | F5-demo · Mostrar desde la PC alta, privacidad y recuperación de entrega con Jira simulado | spec-parte-cierre.md | SP-02, SP-05 y SP-08. La persona sigue el pedido y el operador ve la demora sin filtrar el título. |  |
