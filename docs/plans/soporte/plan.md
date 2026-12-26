# Soporte · Plan por entregas

_Fecha de origen · 2026-12-16_

**Estado:** pendiente · rehecho el 26/12/2026. S1 se programa apenas estén en `main` el período de membresía (N0 de Notificaciones) y Carpetas. Sus canales entran detrás, con la Base común de IA. Ninguna tarea empezó.

**Spec:** [Soporte](spec.md) · [Canales y preguntas](spec-parte-matriz-y-auditoria.md) · [H1–H9 y X1–X5](spec-parte-contratos-y-pruebas.md) · [Diseño](diseno-v3f.md).

## Las entregas

| Entrega | Qué puede hacer la gente al terminar | Arranca con |
|---|---|---|
| S1 · Pedir y ver | Mandar un pedido con capturas y saber en qué está. Plataforma los ve | N0 y Carpetas. Los canales, con cada parte de la Base de IA |
| S2 · Conversar | Leer lo que contesta Soporte, responder, decir si se arregló y borrar | S1 en `main` |
| S4 · Parecidos | Encontrar un pedido igual y sumarse | S2 en `main` |
| S2b · Avisos por WhatsApp | Enterarse sin abrir la app | S2 en `main`. La plantilla, solo para después de 24 horas |
| S6 · Fallas automáticas | Ver las fallas que el sistema reporta solo | S2 en `main` |
| S7 · Por el número de la plataforma | Pedir ayuda sin poder entrar a la app | S1 y S2b en `main`: tocan el mismo WhatsApp |
| S3 · Video | Grabar la pantalla o mandar un video | S2 en `main` |
| S5 · Clasificación | El pedido le llega ordenado al equipo | S1 en `main` y permiso para gastar en probarla |

Cada una es un PR del back y otro del front, con su migración. S1 son dos pares: la pantalla (K1 a B7, B9 y F1 a F6) y los canales (B8a, B8b y F7). S4 y S2b van a la par en chats distintos; S6 y S7, también. Ninguna espera la etapa 10, N12, Módulos ni Jira.

## Forma de trabajo

Primero el contrato (K). Después back y front a la par, con TDD donde hay lógica y la prueba dirigida de cada fila. **R** marca lo que la revisión del final mira con lupa: permisos, aislamiento, privacidad y lo que sale a un tercero. Cada cambio que se ve trae su prueba y su página del manual en el mismo commit. Todo se prueba con el Jira simulado. Ningún agente toca SOP ni su clave.

## S1 · Pedir y ver

Las reglas, el contrato, los datos y los casos SP-01 a SP-15 están en la [spec](spec.md). Los números entre corchetes son las [decisiones por preguntar](spec.md#qué-está-decidido-y-qué-se-propone).

### Contrato

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| K0 · Lo que entró antes | Confirma en `main` cómo se lee el período, el menú de Carpetas, si ya está el historial de avisos y la última migración. Antes de B8a, la declaración de la Base de IA. Lo que difiera va a «Cambios al contrato» | — | Las filas de «Qué verificar al arrancar», y que `alinear-etapas` nombre a Soporte (H9) | N0 y Carpetas |
| K1 · R · Contrato, permisos y módulo | `HelpdeskFeature.cs` y su contribuidor, apagado de entrada. `Permissions.Helpdesk` (`Request`, `ReadAll`) con `Includes`, proyectado desde la empresa como `assistant.use`; `PlatformPermissions.Helpdesk.Read`; sus textos. `HelpdeskRequestErrors.cs`, contratos HTTP y rutas con 501. Migración de permisos: `helpdesk.request` a todos los roles [1], `helpdesk.readall` al Dueño y `platform.helpdesk.read` al operador inicial. OpenAPI y tipos del front | `AssistantFeatureDefinitionContributor.cs`, `BusinessFormEntryController.cs`, `20261212141500_SystemRoleFormRulesPermissions.cs` y `20261209200112_PlatformOperatorIntegrationPermissions.cs` | `AccessDeclarationTests`, `ModuleControllersTests`, `IdempotentActionsTests`, `PermissionInclusionsTests` y la parte propia de `RouteIsolationMatrixTests`. La migración suma una sola vez y no cambia lo demás | K0 |

Si [1] queda en «solo los roles de sistema», la migración toca dos roles y nada más cambia.

### Back

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| B1 · R · El pedido y quién lo ve | `Domain/Helpdesk/` con `HelpdeskRequest`, `HelpdeskParticipant` y `HelpdeskRequestFile`. `HelpdeskAccessPolicy.cs`, D1 en una función pura. `HelpdeskRequestService.cs` crea bajo el bloqueo de la persona y ahí cuenta la última hora. `HelpdeskRequestQueryService.cs`, su reader y `HelpdeskRequestIdempotencyContributor.cs`. Migración de las cinco tablas con RLS, índices, `GRANT` e inventario. Si N1 no lo hizo, repite el reparto de períodos y agrega «activo o suspendido ⇔ tiene período» | `FormEntrySubmitService.cs`, `FormEntryIdempotencyContributor.cs` y `FormEntryAccessGuard.cs` | SP-01 a SP-04 y SP-10 con dos copias. `DataClassificationTests`, `StorageLocationTests` y `SortMapTests`. La lista hace las mismas consultas con 10 filas y con 100 | K1 |
| B2 · R · Capturas | `HelpdeskFileUseContributor.cs` y la ruta de la captura. En el núcleo, `FileUseDefinition` suma «limpiar la imagen» y `FileIntake.cs` la vuelve a codificar sin los datos de la cámara, solo para quien lo pide | `FormsFileUseContributor.cs` | SP-09. En `FileIntakeTests`, una foto con ubicación entra sin ella y un uso que no lo pide queda igual | B1 |
| B3 · Topes de Plataforma | `HelpdeskSettings.cs`, su servicio y `PlatformHelpdeskSettingsController.cs`, con mínimo, máximo, motivo y versión | `PlatformFormSettingsController.cs` y su servicio | `HelpdeskSettingsTests`: 403 sin segundo factor, 409 con versión vieja y el valor nuevo que rige en otra copia sin reiniciar | B1 |
| B4 · R · La bandeja | `helpdesk.publish-request` y `HelpdeskTicketPublishService.cs`: lee dentro de la organización, sale y guarda en `platform.HelpdeskTickets`, por revisión. `PlatformHelpdeskService.cs` y su controller: la lista sale de la central; abrir entra con `PlatformActionGuard`. `HelpdeskDeliveryNotificationSource.cs` avisa a Plataforma si algo lleva más de una hora sin pasar a Jira | `PlatformRecoveryService.cs`, `AccountRecoveryReader.cs` y `PlatformDomainService.cs` | SP-08. El mensaje repetido o desordenado no vuelve atrás. Ninguna transacción toca las dos bases | B1 |
| B5 · R · La salida a Jira | `IHelpdeskTicketClient.cs` y `JiraTicketClient.cs`, sin reintentos propios ni cuerpos en los logs. `HelpdeskOptions` valida al arrancar. `HelpdeskDeliveryService.cs` es el turno `helpdesk.deliver-requests`: busca, crea, anota y suma cada captura. El doble `FakeJiraServer` en `TestFeatures/HelpdeskJira`, que `RealE2ESetup --fake-jira` levanta y `AppHost.cs` suma en desarrollo | `FormsQueuedMessageContributor.cs`, `FormActionTurnWriter.cs` y `WhatsAppMetaGraphClient.cs` | SP-05, SP-06 y X5. `ExternalWaitQueueTests` y `QueuedMessageFairnessArchitectureTests`. Con 200 pendientes de una organización, el de otra sale en el turno siguiente | B1, B2 |
| B6 · R · La señal y el estado | `HelpdeskWebhookController.cs` y su servicio: firma sobre los bytes, ubica en la central, anota en la organización y encola `helpdesk.refresh-requests`. `HelpdeskRefreshService.cs` relee y cambia el estado solo si es más nuevo. `Helpdesk` al final de `LiveNoticeKind` y `HelpdeskLiveNoticeGuard.cs` | `WhatsAppWebhookController.cs` y `FormsLiveNoticeGuard.cs` | SP-07, X4 y la parte de S1 de H1 y H2. Una señal repetida mil veces deja una sola relectura | B4, B5 |
| B7 · R · Conservar, dar de baja y apagar | `HelpdeskRetentionJob.cs` y su servicio, `HelpdeskAccountDeletionParticipant.cs`, y la pausa de los turnos con el módulo apagado | `FormDocumentRetentionService.cs`, `FormsAccountDeletionParticipant.cs` y `FormsModuleOffKeepsDataTests.cs` | SP-11 y SP-15. `TableRetentionTests` y la guarda propia de datos personales | B4, B5 |
| B8a · R · Consultar por los canales | `HelpdeskReadSource.cs`, `PlatformHelpdeskReadSource.cs`, `HelpdeskRequestDatasetSource.cs` y `HelpdeskScreenSource.cs`, con sus textos y ejemplos en los recursos del módulo. Cuatro artículos en `Help/Articles/helpdesk/`, `CapabilityCoverage/helpdesk.tsv`, las preguntas en `TestFeatures/ChannelQuestions/helpdesk` y los ejemplos de MCP en la ficha. WhatsApp se suma solo con E2 | `FormReadSource.cs` y `FormCatalogDatasetSource.cs` | SP-13. `CapabilityDeclarationTests`, `CapabilityCoverageTests` y `McpDocumentationTests`. Lo excluido, llamado por su nombre, no hace nada | B1, B3, B4, y E1a y E1b de la Base de IA |
| B8b · R · Pedir desde el chat y MCP | `HelpdeskActionSource.cs`, con `ConfirmIn` en el chat y `NeedsScreen` si es privado o no entra en la tarjeta. `HelpdeskActionWriter.cs` en la Api: uno solo para WhatsApp [2] y MCP [3], que deja el recibo en la transacción del alta. Los casos para calificarla | `OrganizationUserActionSource.cs` y el escritor de invitar | SP-14 y SP-10 por MCP. `AssistantActionDeclarationTests` y `AssistantActionCatalogTests`: la tarjeta muestra todo lo que se guarda | B8a y E3 de la Base de IA |
| B9 · Documentos y retiro | `docs/features/soporte.md` con la matriz vigente, `docs/manual/soporte/`, `docs/guides/quitar-soporte.md`, `docs/despliegue/jira.md` con sus claves en `configuracion.json`, y lo que queda en Jira en la privacidad | La ficha y la guía de Integraciones | `ModuleRemovalGuideTests`, `ConfigurationInventoryTests` y `build.test.mjs`. Quitado una vez con la base vacía: compila, pasan los tests y se puede ingresar | B1 a B7. Lo de los canales, con B8a y B8b |

**Si llega mil veces.** Un pedido es una fila con tope por hora y sin correo. La bandeja pagina. A Jira va de a uno por organización, con espera creciente y su `Retry-After`. Nada consulta por reloj, salvo la limpieza diaria.

### Front

En `src/modules/helpdesk/`.

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| F1 · Módulo y contrato | `registration.ts`, `paths.ts` (`/org/soporte` y `/plataforma/soporte`), los clientes y los textos es y en. Un lugar nuevo al pie del menú, sobre Administración: `placement` en `shared/modules/types.ts` y `Sidebar.tsx`; en el teléfono, en «Más» | `modules/integrations/` | Zod estricto contra los ejemplos. El menú con y sin módulo, permiso y panel abierto, en las cuatro marcas | K1 y Carpetas |
| F2 · R · La lista y un pedido | `HelpdeskPage.tsx` con «Míos / De todos», filtros en la dirección y aviso en vivo, y `RequestPanel.tsx` | La lista de Usuarios, el panel de Documentos recibidos y `SegmentedControl.tsx` | SP-02 a SP-04 y SP-07 desde la pantalla: vacío inicial y tras volver, enlace directo, 403, 404, cambio de organización, teclado y 320 px | F1 |
| F3 · R · Nuevo pedido | `NewRequestPage.tsx`: privacidad y lo que recibe el proveedor antes de enviar, capturas, revisión en el teléfono y borrador en memoria | `useFormEntryUpload.ts`, `useFileUpload.ts` y `useIdempotentMutation.ts` | SP-01, SP-09 y SP-10. Corregir y reintentar conserva lo escrito. Cerrar sesión lo borra | F1 |
| F4 · Reportar una falla | El aviso de error admite una acción que aporta un módulo (`queryClient.ts` y `shared/modules/types.ts`). Soporte suma «Reportar el problema», con la pantalla y el código | `toastErrorWithCode` | SP-12. Sin el módulo o sin permiso queda «Copiar código», como hoy | F3 |
| F5 · La bandeja | `PlatformHelpdeskPage.tsx` en Gestión, con su panel y el enlace a Jira | `areas/platform/recoveries/` | SP-05 y SP-08 desde la pantalla: falta pasarlo a Jira, sin permiso y organización cerrada | F1 |
| F6 · Configuración de Soporte | `PlatformHelpdeskSettingsPage.tsx` en Administración | `PlatformFormSettingsPage.tsx` | Segundo factor, 409 con lo escrito a la vista, mínimo y máximo | F1 |
| F7 · La tarjeta | `assistantActions.ts` con `save`, a dónde abre y qué refresca, y «Nuevo pedido» que se completa desde la propuesta. El ícono no pide código: sale de la dirección | `areas/business/roles/assistantActions.ts` y `useAssistantProposal.ts` | SP-14 desde la app y la pregunta 1 con el panel abierto y cerrado | F3, B8b y E3 de la Base de IA |

### Quién responde por cada caso

| Caso | Tareas responsables |
|---|---|
| [SP-01](spec.md#aceptación-de-contrato) | B1, B5, F3 |
| [SP-02](spec.md#aceptación-de-contrato) | B1, B2, F2 |
| [SP-03](spec.md#aceptación-de-contrato) | B1, F2 |
| [SP-04](spec.md#aceptación-de-contrato) | B1, F2 |
| [SP-05](spec.md#aceptación-de-contrato) | B4, B5, F5 |
| [SP-06](spec.md#aceptación-de-contrato) | B5 |
| [SP-07](spec.md#aceptación-de-contrato) | B6, F2 |
| [SP-08](spec.md#aceptación-de-contrato) | B4, F5 |
| [SP-09](spec.md#aceptación-de-contrato) | B2, F3 |
| [SP-10](spec.md#aceptación-de-contrato) | B1, B8b, F3 |
| [SP-11](spec.md#aceptación-de-contrato) | B7, B8a, F1 |
| [SP-12](spec.md#aceptación-de-contrato) | F4 |
| [SP-13](spec.md#aceptación-de-contrato) | B8a |
| [SP-14](spec.md#aceptación-de-contrato) | B8b, F7 |
| [SP-15](spec.md#aceptación-de-contrato) | B7 |

### Si el período o la Base de IA se demoran

- **Sin N0** se puede adelantar lo que no guarda autoría: K1, el doble de Jira y su adaptador (B5, sin el turno), la limpieza de imágenes del núcleo (B2), los topes (B3) y las pantallas F1, F3 y F6. B1 espera: hacerlo sin el período obligaría a rehacer «Míos» y la privacidad. N0 es chica y no espera nada.
- **Sin la Base de IA** va todo menos B8a, B8b y F7, y la pantalla se puede usar. S1 no se da por terminada sin ellas.

### Textos para los chats

**Contrato y back.**

> Programá K0, K1, B1 a B7 y B9 de S1 en `docs/plans/soporte/plan.md`, en ese orden. B8a y B8b van cuando entre su parte de la Base de IA. Leé primero la spec y su parte de canales. Quién ve un pedido lo decide una sola función, y la usan la lista, el detalle, las capturas, los totales, la IA y MCP. La autoría va con el período de membresía. El pedido y la bandeja se hablan por mensajes: ninguna transacción toca las dos bases. A Jira se le habla solo por su adaptador y siempre con el simulado. No sumes conversación, video, avisos por WhatsApp ni un botón para contestar desde la bandeja. Avisá cuando el contrato se pueda tomar.

**Front.**

> Programá F1 a F6 de S1 en `docs/plans/soporte/plan.md` del back, con el contrato de K1. F7 va detrás de B8b. Mandan los tableros de «Pantallas» de la spec, con los cambios de `diseno-v3f.md`. Qué se puede hacer lo dice `can`. Antes de enviar, la persona ve quién lo va a leer y qué datos salen. Al cerrar sesión o cambiar de organización no queda borrador, captura ni consulta. Esperá a Carpetas para tocar el menú.

## S2 · Conversar

| Tarea | Qué hace | Prueba |
|---|---|---|
| K2 · Contrato de S2 | Rutas, `helpdesk.delete`, `platform.helpdesk.manage` y los días para contestar | Contrato y permisos, y la versión anterior del front sin romperse |
| B10 · R · Leer la conversación | `HelpdeskMessages` y `HelpdeskFacts`. La relectura suma historial y comentarios completos. La red diaria y la del arranque, por instalación | H1, H2 y X2: nota interna, edición, retiro, página incompleta y dos cambios entre lecturas |
| B11 · R · Responder | La respuesta sale por el mismo turno de la organización, después de lo que ya esperaba | X1 y X5. Acuse perdido: un solo comentario |
| B12 · R · ¿Se arregló? | Confirmar comenta. «Sigue pasando» vuelve a abrir y comenta una vez. El plazo lo mira el reloj | Dos resoluciones, confirmación vieja, seguidor, vencida y transición ya hecha |
| B13 · Novedades | Comprobante de lectura y aviso en vivo a quien participa. Con N1 en `main`, `HelpdeskNoticeHistorySource.cs`; si no, `HelpdeskNotificationSource.cs` en la campana de hoy | H5 y D4. Un hecho repetido avisa una vez y otra respuesta vuelve a avisar. A quien perdió el acceso no le aparece ni le suma |
| B14 · R · Borrar y conciliar | Eliminar lo cerrado con sus capturas. El operador resuelve un vínculo dudoso con motivo y segundo factor | Con algo por salir, no se borra. Sin permiso, 403. La conciliación corre una vez |
| B15 · Canales de S2 | `my_helpdesk_messages@1`, `org_helpdesk_request@1` y las tres acciones | Las preguntas 1, 6 y 12. Consultar no marca leído |
| F8 · R · La conversación | El hilo y la caja en el panel, y las filas con novedades | Dos pestañas, página que falla, respuesta que no salió y pérdida de acceso con texto escrito |
| F9 · ¿Se arregló? y borrar | La pregunta con su plazo, y la confirmación para eliminar | Explicación obligatoria al reabrir, doble toque y enlace a algo borrado |

## S4 · Parecidos

| Tarea | Qué hace | Prueba |
|---|---|---|
| B16 · Buscar parecidos | `HelpdeskSimilarReader.cs` con índice GIN, hasta tres | Acentos y comienzos de palabra. Un privado nunca aparece, ni a su autor. El texto buscado no queda en los logs |
| B17 · R · Sumarse | Participante nuevo y comentario en Jira, bajo el bloqueo del pedido | X3 y D5. Doble toque, cierre a la vez y quien vuelve a entrar |
| F10 · Sugerencias y adhesión | Dentro del alta, sin perder el borrador. La tarjeta del chat ofrece el parecido antes de crear otro | Respuestas fuera de orden, abrir y volver, y cerrado mientras lo lee |

## S2b · Avisos por WhatsApp

| Tarea | Qué hace | Prueba |
|---|---|---|
| B18 · R · Mandar por el número de la plataforma | `IServiceNoticeSender` en el núcleo, su versión apagada y la de WhatsApp: texto con la ventana abierta, plantilla después. `soporte_novedad` en el inventario | X3 y X5. Ventana que vence en la cola, sin plantilla, sin teléfono y número desconectado: queda la campana, con su motivo |
| B19 · R · A quién y de qué | `IServiceNoticePreference`, los tres interruptores y el silencio por pedido. Agrupa por episodio y persona | Dos organizaciones con la misma cuenta. Silencio que vence. Contestar el aviso devuelve el enlace |
| F11 · Elegir de qué enterarse | «Avisos del pedido» en el panel y las preferencias | Dos sesiones que editan a la vez y número sin verificar |

La plantilla se puede mandar a Meta hoy, para que la aprobación no frene.

## S6 · Fallas automáticas

| Tarea | Qué hace | Prueba |
|---|---|---|
| B20 · Capturar sin frenar | La falla va a una cola acotada en memoria, con lo que se descartó contado. Quedan afuera las de Soporte, la base y RabbitMQ | Una tormenta no demora un pedido ni se llama a sí misma |
| B21 · R · Incidentes | Uno por huella y ámbito, tope diario, contador y una reapertura. El diagnóstico, solo en Plataforma | H4. La misma falla en dos organizaciones y en Plataforma son tres cosas separadas |
| F12 · Ver las del sistema | La fila en «De todos» y el diagnóstico en la bandeja | Quitar la lectura total con la ficha abierta |

## S7 · Por el número de la plataforma

| Tarea | Qué hace | Prueba |
|---|---|---|
| B22 · R · La opción «Soporte» | `WhatsAppBotAction.Support` al final del enumerado, y un puerto neutral que Soporte implementa. Sin el módulo, la opción no se ofrece | H7. Retirar Soporte deja el ingreso, los equipos y las respuestas igual |
| B23 · R · El recorrido guiado | `HelpdeskChatDrafts`, un paso por mensaje, y el alta con la identidad de esa cuenta | D3: cero, una y varias organizaciones, sin verificar, revocada antes de confirmar, botón viejo, operador que toma el chat y el mismo mensaje en dos copias |
| F13 · La opción en la configuración | En «Respuestas automáticas» de Plataforma | Con el módulo apagado se ve por qué no se puede elegir |

## S3 · Video

| Tarea | Qué hace | Prueba |
|---|---|---|
| B24 · R · Permiso y subida | `IFileUploadGrants` en el núcleo y su versión por la Api. Partes de 4 MB, un archivo por pedido | H6. Repetir, renovar a la vez, vencer a mitad y limpiar lo abandonado |
| B25 · R · Verlo por partes | Lectura por rangos en el puerto de archivos y permiso corto de reproducción | Quitar el acceso entre dos rangos. Un archivo que no se puede posicionar no se carga entero |
| F14 · R · Grabar | Aviso, permiso del navegador y barra visible al navegar | Negar, cancelar, llegar al límite y cambiar de organización: no queda nada grabando |
| F15 · Subir y ver | Progreso, reanudar, renovar y el visor | Cortar al 64 %, perder el permiso y quitar el video sin perder el texto |

## S5 · Clasificación

| Tarea | Qué hace | Prueba |
|---|---|---|
| B26 · R · Ordenar el pedido | El puerto neutral, su versión apagada y la del Asistente, con su cupo y su libro de gasto. Un minuto como mucho | Sin IA, sin cupo, tarde o con una opción inventada: sale igual y una sola vez. Lo que dice el pedido no da órdenes |
| F16 · «Lo ordena» | Una línea en lo que recibe el proveedor | Nunca muestra prioridad, componente ni motivo |

## Para usarlo en serio

Nada de esto frena la programación. Lo hace o lo autoriza Ezequiel, y el agente lo comprueba con él.

| Paso | Para qué | Cuándo |
|---|---|---|
| Crear en Atlassian una cuenta de servicio que vea solo SOP y cargar su clave en el lugar de los secretos | Que S1 mande de verdad | Con S1 lista |
| Crear la señal de Jira con su secreto, filtrada por la etiqueta de esta instalación | Que el estado vuelva solo | Cuando haya una dirección pública: el túnel de desarrollo o el despliegue |
| Probar con dos instalaciones que ninguna recibe lo de la otra | SOP se comparte con ArquitecturaBase | Antes de prender la señal |
| Mandar a aprobar `soporte_novedad` en los dos idiomas | Avisar después de 24 horas | Ya |
| Autorizar un gasto acotado, de unos USD 3 para S1, para probar la acción con la IA de verdad y, después, S5 | Que el chat ofrezca «Enviar a soporte» | Con B8b lista |

## Con quién se cruza

| Pieza | Con quién | Cómo se evita |
|---|---|---|
| `Permissions.cs`, `PlatformPermissions.cs`, sus textos y los roles | Módulos, Notificaciones y paneles | Solo en K1 y K2. La migración se rehace sobre la última |
| `Member.PeriodId` y su restricción | Notificaciones | N0 es suya y va antes. La restricción la agrega quien entre primero, N1 o S1 |
| `LiveNotice.cs` | Módulos y Notificaciones | El valor nuevo, al final |
| `Sidebar.tsx`, `shared/modules/types.ts` y «Más» | Carpetas y los demás | Después de Carpetas, una entrada por chat |
| `FileIntake.cs` | Archivos de la etapa 10 | Un paso optativo, sin cambiar lo demás |
| `PlatformWhatsAppBotWriter.cs` y las plantillas del sistema | Trabajos de WhatsApp y Base de IA | Recién en S2b y S7, un solo dueño |

## Revisión y cierre

La revisión de cada entrega busca, además de lo de siempre: que un total, un error o un tiempo de respuesta no delate un privado; que nada del período anterior reviva; que a Jira no vaya un dato que la pantalla no mostró; que un corte no deje dos tickets, y que los logs no tengan títulos, textos ni enlaces.

**Cambios al contrato.** Vacío al empezar. Acá se anota cada ajuste que haga K0 o quien programa, con su prueba.

## Verificación de la etapa soporte

Sobre una copia del corte de cada entrega, con el Jira simulado, tres personas, dos organizaciones y una cuenta en las dos.

- **E2E real:** `scripts/test-e2e-real-soporte.mjs` del front, con los casos de la entrega.
- **Recorrido:** `scripts/recorrido-usuario-soporte.mjs`, a 1440 y 390. Intenta romperlo: doble envío, dos pestañas, permiso quitado con el panel abierto, volver a entrar a la organización y perder la conexión con una captura a medio subir.
- **Galería:** los tableros de la entrega según [diseño](diseno-v3f.md#qué-tablero-manda-hoy), en las cuatro marcas y los dos idiomas, y a 320.
- **Preguntas:** las de la [parte de canales](spec-parte-matriz-y-auditoria.md#las-preguntas), por los tres canales y sin el permiso.
- **Carga:** una organización con 10.000 pedidos y otra que manda mil, entre cien. En reposo, ninguna consulta propia.

Con autorización y aparte: Jira, Meta y Azure reales. Lo que solo se probó con un simulado queda anotado como pendiente.
