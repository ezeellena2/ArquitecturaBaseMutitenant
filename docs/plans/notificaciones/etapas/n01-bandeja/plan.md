# N1 · Historial de avisos

> Premisas · 🔴 0 · 🟡 0

**Estado:** en curso · B1 y B2 integrados. B3 y contrato interno de B4 en preparación · [spec](spec.md) · [plan del área](../../plan.md)

**Quién:** lo programa Codex, esta entrega y las que siguen. Lo revisa quien escribió el plan, contra la especificación y la [condición de cierre](../../../../guides/condicion-de-cierre.md). Arranca con el aviso del coordinador.

**Spec:** [Historial de avisos](spec.md)

**Al terminar:** Lucía se entera de que le aprobaron la S-082, la encuentra un mes después y lo puede preguntar. También puede preguntar qué sigue esperando.

Hay tres entregas. **Preguntar** abarca B1 y B2, **guardar** reúne B3 a B10 y **la pantalla** corresponde a F1 a F4. Con [N0](../n00-cimientos/plan.md) integrado, el historial va antes del corte. B3 y el contrato interno de B4 avanzan sin esperar el turno de esquema. La tabla y los cambios de contrato público esperan su turno y la pantalla requiere K1.

## Contrato

### K0 · Mirar antes de tocar

Contrastar la spec con `main`: N0, Carpetas y K1 integrados, y qué dejó la base común de IA. Ver si cambió algo en el tablero aprobado. Si ya hay un ambiente con datos, N0 tiene que estar desplegado; si no, alcanza con `main`.

### K1 · Lo que comparten back y front

Primero el contrato: los modelos, las rutas nuevas y los campos que se suman, con su documento generado y los tipos del front. Fijar ahí el formato de `id` y los valores de `kind`: sin eso el front no puede arrancar. La ruta entra con su servicio y devuelve la lista vacía hasta B5: así no hay respuestas 501 que limpiar.

K1 · E1b ya entró. Al incorporar cada escritura personal del historial, justificar su exclusión en `CapabilityCoverage/notifications.tsv` como la lectura de la campana. No registrar por anticipado rutas que aún no existen.

**B4 interno.** Módulos E2 B12 y Formularios usan [INoticeHistoryWriter](../../../../../src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Notifications/INoticeHistoryWriter.cs) en la transacción del hecho. El productor autoriza y aporta [NoticeHistoryItem](../../../../../src/ArquitecturaBaseMultitenant.Application/Models/Notifications/NoticeHistoryItem.cs) con identificadores estables y dos etiquetas visibles. El núcleo relee el período bajo bloqueo. El adaptador debe comprobarlo al insertar y garantizar una sola fila por organización, período, tipo y hecho. Solo se registra al completar la persistencia. El plazo se recibe de B9. No hay envío ni segunda copia del historial.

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
| B4 · La tabla y quien escribe | B3 | En curso. `NoticeEntryConfiguration.cs`, `INoticeHistoryWriter`, `NoticeHistoryWriter.cs` y `NoticeHistoryRepository.cs`. Pendientes `NoticeHistory` (tabla, RLS, búsqueda y función de vencimientos), el reparto de N0, `NOT VALID` y `VALIDATE` por separado si siguen pendientes. Registrar al contar con limpieza por período (B8) y `INoticeHistoryRetentionReader` de Plataforma (B9) | `FormActionDeliveryHistoryWriter.cs`, que también escribe en la transacción de otro, y `FormCatalogReferencesBackfill` | `NoticeHistoryWriterTests`, `NoticeEntryConfigurationTests` y `NoticeHistoryRepositoryTests` cubren mapeo, período vigente y duplicados en memoria. Falta AV-01D en PostgreSQL con dos copias y reversión. La restricción choca con pruebas que cambian el estado de un miembro por SQL: `FormPersonDataTests`, `UserTenantAccessIndexTests`, `InvitedLoginCodeTests`, `FormsMembershipEndTests.Retention`, `WhatsAppAttentionParityTests` e `InvitationRetentionTests` |
| B5 · Leer el historial | B4 | `NoticeHistoryReader.cs`, `INoticeHistorySource`, `NoticeHistoryService.cs` y `NoticeEntriesController.cs`; la búsqueda por número | `OrganizationAuditReader.cs` con su cursor | `NoticeHistoryTests`: dos con la misma hora no se pierden; sin permiso sobre un formulario, sus novedades no están, y la página sale completa; `SearchIndexTests` y `ConstantQueryCount` |
| B6 · La campana con novedades | B5 | `NoticeHistoryNotificationSource.cs`; en `NotificationListBuilder`, el orden y `group`; en el servicio, el leído de una novedad. `FormApprovalsNotificationSource.cs` deja en el `id` solo el formulario, y está leído si nada llegó después de `ReadAtUtc`: marcar de nuevo actualiza esa fecha | `FormApprovalsNotificationSource.cs` | `NotificationServiceTests` y `NotificationsTests`: pendientes primero, 50 en total, el leído del front viejo, y aprobar la más nueva de tres |
| B7 · La primera novedad | B5 | `FormApprovalNoticeIssuer.cs`, al que `DecideAsync` ya llama en su transacción: el servicio no crece. `Modules/Forms/Services/FormDecisionNoticeHistorySource.cs` | `FormApprovalNoticeIssuer.cs` | `FormApprovalNoticeTests`: los casos de AV-01D, con dos copias |
| B8 · Se va lo que no corresponde, y el aviso en vivo | B4 | `NoticeEntriesMembershipEndParticipant.cs`; `NotificationReadCleanupJob.cs`, que entra solo donde la función dice que hay; un tipo de aviso en vivo con su guarda; `PersonalDataPurgeTests`, `StorageCrossings.txt` y el inventario | `FormsMembershipEndParticipant.cs`; `tenant.list_organizations_with_due_form_documents`, como la usa `FormDocumentRetentionRepository.cs`, y `AssistantLiveNoticeGuard.cs` | `NoticeHistoryIsolationTests`: salida, baja, vencimiento en una organización suspendida, RLS y la sesión abierta en otra organización |
| B9 · El plazo | B3 | una columna en `PlatformSettings` con su propia migración, su método y su validador, aparte de `UpdateRules`, que está en su tope de tamaño; el contrato; la fila en [lo que va en pantalla](../../../../despliegue/en-pantalla.md) | `PlatformOutboxValidity`, el último que se sumó | `PlatformSettingsTests` y `PlatformSettingsServiceTests`: AV-01G |
| B10 · Preguntar por el historial | B5, y E1a y E1b de la base de IA | `my_notice_history` en `NoticeReadSource.cs`; el artículo «Avisos» en `Help/Articles/notifications/`, con sus pasos y sus `keywords`; `NoticeScreenSource.cs` con `business.notices`, `personal.notices` y `platform.notices` | `RoleScreenSource`, de la base | la batería de `TestFeatures/ChannelQuestions/notifications`: las preguntas 1 a 5 por cada persona, y sin permiso |

## Front

Para F1 ya están `text`, `group`, `missing` y la marca de lectura. La [spec](spec.md#contrato) fija los identificadores y tipos. Hasta contar con lista, detalle, guardado y plazo en el contrato generado, F2 prueba el selector y la ficha de Empresa con un origen simulado. «Ver avisos» abre la lista disponible del perfil. La entrada de menú y la conexión del historial esperan ese contrato.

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


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../../rules/documentacion.md) | Sí | T1 · B1–B2 y B10. Distinguir lo que espera a Lucía de lo que ella cargó. | `FormApprovalReadSource.cs` | AV-01F. La 82 pendiente indica desde cuándo espera. |  |
| ★ [Qué queda afuera](../../../../rules/capas-y-flujo.md) | Sí | T2 · K1 y F2. Limitar el historial a Empresa y conservar la campana en los tres accesos. | `NotificationsPage.tsx` | Personal y Plataforma muestran solo la lista actual. |  |
| ★ [Qué puede fallar](../../../../rules/result-y-errores.md) | Sí | T3 · B1. Aislar fallas de cada fuente por HTTP y chat. | `ReadSavepoint.cs` | AV-01E. Si falla la primera o una intermedia, siguen las demás y se informa la omisión sin revelar áreas vedadas. |  |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../../rules/modulos.md) | Sí | T4 · B1 y B4. Mantener la campana y el historial en el núcleo. | `INotificationSource.cs` | La compilación del núcleo prescinde de referencias a módulos. |  |
| ★ [Se quita sin romper nada](../../../../rules/modulos.md) | Sí | T5 · B2 y B7. Registrar las decisiones desde Formularios por los puertos comunes. | `FormsModule.cs` | Apagar o quitar Formularios oculta sus consultas en Claude y Asistente. Siguen las demás fuentes. |  |
| ★ [A quién necesita y quién lo necesita](../../../../rules/modulos.md) | Sí | T6 · K0. Verificar período N0 y capacidades de IA antes de ofrecer lecturas a otros canales. | `NoticeReadSource.cs` | AV-01B. Tras reingreso desaparecen los avisos y el chat anteriores. |  |
| ☆ [Se prende por organización](../../../../rules/modulos-habilitados.md) | Sí | T7 · B5 y F2. Respetar la habilitación de Formularios en cada organización. | `FormApprovalsNotificationSource.cs` | Apagado, se explica la ausencia solo a quien tenía novedades. Al reactivarlo vuelven las vigentes. |  |
| ☆ [Podría separarse como servicio](../../../../rules/capas-y-flujo.md) | No | La decisión y su novedad se confirman juntas en la transacción de origen. Separarlas rompería AV-01D. |  |  |  |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../../rules/multitenancy.md) | Sí | T8 · B3–B5. Aislar cada fila por organización y período de la sesión con filtro y RLS. | `NotificationReadConfiguration.cs` | AV-01B. Un recurso ajeno devuelve 404 y nunca suma al total. |  |
| ★ [Permisos](../../../../rules/permisos.md) | Sí | T9 · B2. Separar decidir, cargar y leer respuestas. Revalidar el acceso en cada consulta. | `FormApprovalReadSource.cs` | Sin el permiso correspondiente se oculta esa lectura. Un corrector anterior conserva las restricciones del servicio. |  |
| ★ [Base y migración, con dos versiones a la vez](../../../../rules/persistencia-ef.md) | Sí | T10 · B4 y B9. Separar tabla, reparto y validación del período cuando correspondan, y columna del plazo. | `NotificationReadsMigrationTests.cs` | La versión anterior sigue leyendo la campana aunque sus decisiones carezcan de novedad. Revertir deja la tabla sin uso. |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../../rules/datos-personales.md) | Sí | T11 · B8. Borrar al salir o dar de baja. Excluir datos de organización de la exportación personal. | `FormsMembershipEndParticipant.cs` | PersonalDataPurgeTests cubre la baja. Al volver solo aparecen hechos del nuevo período. |  |
| ★ [Auditoría](../../../../rules/auditoria.md) | No | La auditoría de organización expondría el historial privado de otra persona. La decisión sigue en Formularios. |  |  |  |
| ★ [Crecimiento e históricos a diez años](../../../../rules/ciclo-de-vida.md) | Sí | T42 · B4–B9 · Crecimiento ilimitado en altas. Hipótesis de ensayo por copia con índices, 10.000 novedades/día de 1 KiB y otras tantas marcas de atención de 256 bytes. Leer o guardar una novedad actualiza su fila, sin adjuntos ni revisiones · Escala a 10 años, 36,5 millones de cada clase y 43,5 GiB antes de purga. Al pico sostenido con limpieza al día, hasta 3,65 millones de novedades y 900.000 marcas, unos 3,7 GiB por copia · Operación consultar pendientes vigentes y marcas por cuenta e id, hasta 50 en campana. Sin contadores históricos en el cliente · Historia privada por cursor, sin réplica analítica. Recuperar desde respaldo y conciliar bajas y vencimientos antes de servir · Índices organización, período, fecha e id, búsqueda por etiquetas y limpieza por vencimiento · Retención H01 operativa para novedades, de 30 a 365 días según alta o hasta salir. Marcas centrales a 90 días o baja. Purga por lotes salvo conservación obligatoria · Aislamiento RLS, período, módulo y permisos vigentes en cada lectura. F1 y F2 sin persistencia local | `NotificationReadCleanupJob.cs` | Volumen B5 y B8 con millones de filas, 90 % en una organización. Medir bytes e índices, consultas constantes, cursor sin saltos, sin fuga ni bloqueo de la otra al purgar y restaurar. |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../../rules/validacion.md) | Sí | T12 · B5 y B9. Validar cursor y plazo. Distinguir suspensión de recurso inaccesible. | `OrganizationAuditReader.cs` | AV-01B y G. Suspensión da 403, ajeno da 404 y se rechaza el plazo inválido. |  |
| ★ [Dos personas a la vez y no repetir](../../../../rules/concurrencia.md) | Sí | T13 · B4 y B7. Unificar por período, tipo y hecho dentro de la transacción. | `FormApprovalNoticeIssuer.cs` | AV-01D. Dos copias dejan una novedad. Un fallo antes de confirmar deja cero. |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../../rules/fechas-y-zonas.md) | Sí | T14 · B3 y F2. Persistir instantes UTC y mostrar fechas completas en la zona de quien consulta. | `DateText.tsx` | Al cambiar de zona se conserva el instante de vencimiento. Guardar no lo extiende. |  |
| ☆ [Límites que se cambian en pantalla](../../../../rules/validacion.md) | Sí | T15 · B9 y F4. Configurar 30 a 365 días en Plataforma, inicialmente 90. | `PlatformSettingsPage.tsx` | AV-01G. Cambiar a 30 afecta solo altas nuevas. Dos ediciones simultáneas producen un conflicto. |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../../rules/documentacion.md) | Sí | T16 · F1–F2. Seguir NT1-Avisos y M-NT1-Avisos, con estados de V3B. | `NotificationsPage.tsx` | Comparar a 1440 y 390. Solo se ofrecen operaciones disponibles en N1. |  |
| ★ [Textos y traducciones](../../../../rules/textos-y-traducciones.md) | Sí | T17 · B1 y F1. Servir textos por área en español e inglés. | `NotificationTexts.cs` | Verificar paridad y mensajes parciales localizados sin perder los campos del cliente previo. |  |
| ★ [Paginado, búsqueda y filtros](../../../../rules/paginado-y-busqueda.md) | Sí | T18 · B5. Paginar por fecha e identificador tras filtrar visibilidad y buscar por número o formulario. | `OrganizationAuditReader.cs` | AV-01A y B. Dos filas simultáneas aparecen una vez. 82 encuentra ambas series y S-82 solo la suya. |  |
| ★ [Celular y accesibilidad](../../../../rules/tests.md) | Sí | T19 · F2. Mantener navegación por teclado y retorno de foco en lista y detalle. | `AuditPage.tsx` | A 390 se puede buscar, abrir y volver. Al perder acceso desaparece el contenido. |  |
| ☆ [Marca](../../../../rules/integrarse-con-lo-comun.md) | Sí | T20 · F1–F2. Usar el marco y los tonos del sistema. | `NotificationList.tsx` | Comparar la galería de las cuatro marcas con los tableros aprobados. |  |
| ☆ [Inicio](../../../../rules/integrarse-con-lo-comun.md) | No | En Empresa se entra por el menú y en los tres accesos por la campana. No se agrega una tarjeta a Inicio. |  |  |  |
| ☆ [Ver cambios sin recargar](../../../../rules/concurrencia.md) | Sí | T21 · B8 y F1. Proteger el aviso en vivo por organización y período y releer al reconectar. | `AssistantLiveNoticeGuard.cs` | AV-01A y B. Las pestañas se igualan tras reconectar y Bosque nunca recibe lo de Delta. |  |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../../rules/integrarse-con-lo-comun.md) | Sí | T22 · B6 y F1. Priorizar Atención dentro de los 50 y conservar Novedades en el historial. | `NotificationBell.tsx` | AV-01A. Se recupera la 51. Leer no resuelve la aprobación y una nueva vuelve a marcar al grupo. |  |
| ☆ [Correo](../../../../rules/emails.md) | Después | N3 · Configurar preferencias y entregas por correo. |  |  |  |
| ☆ [WhatsApp](../../../../rules/integrarse-con-lo-comun.md) | Después | N7 · Enviar avisos por WhatsApp de la organización. |  |  |  |
| ☆ [Recordatorios y demoras](../../../../rules/trabajos-de-fondo.md) | Después | N2 · Programar recordatorios y detectar demoras. |  |  |  |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../../rules/capas-y-flujo.md) | Sí | T23 · B1–B2 y B10. Distinguir campana, aprobaciones, envíos propios e historial. | `NoticeReadSource.cs` | AV-01F. Consultar mantiene el leído y «Qué podés pedirme» ofrece una lectura por clave. |  |
| ★ [Pedir que lo haga](../../../../rules/capas-y-flujo.md) | No | Marcar leído y guardar son acciones de pantalla. Consultar nunca decide una solicitud ni cambia el aviso. |  |  |  |
| ★ [Ícono en la pantalla](../../../../rules/capas-y-flujo.md) | Sí | T24 · B10 y F3. Declarar Avisos en los tres accesos y respetar la versión de contexto declarada. | `RoleScreenSource.cs` | Sin autorización queda solo la pantalla. Con permiso la respuesta identifica el formulario correcto. |  |
| ★ [Ayuda](../../../../rules/documentacion.md) | Sí | T25 · B10. Registrar el artículo Avisos con pasos y palabras clave. | `HelpArticleReadSource.cs` | Preguntar cómo encontrar la 82 lleva a la guía apropiada al acceso. |  |
| ★ [MCP](../../../../rules/api-http.md) | Sí | T26 · B2 y K1. Excluir lecturas personales y escrituras de estado. Conservar ambas versiones organizativas durante un despliegue. | `ReadCapabilityCatalogTests.cs` | AV-01F. Una credencial recibe el esquema y resultado pedidos. Las operaciones personales figuran como inexistentes. |  |
| ☆ [Por WhatsApp](../../../../rules/permisos.md) | Sí | T27 · B1–B2 y B10 con E2. Consultar como empleado autenticado y autorizado. | `ModuleChannelQuestionsTests.cs` | AV-01F. Mismo alcance que en el Asistente. Sin permiso se ocultan los datos. |  |
| ☆ [Reportes](../../../../rules/paginado-y-busqueda.md) | Sí | T28 · B2. Incorporar estado en form_submissions@2 con formrecords.read. | `FormSubmissionDatasetSource.cs` | El total por estado coincide con la planilla y se mantiene el contrato @1. |  |
| ★ [Usarlo desde Claude u otra IA](../../../../rules/integrarse-con-lo-comun.md) | Sí | T26-vista · Empresa autorizada consulta respuestas sin vista de confirmación. Exclusiones personales y alcance en T26 | `ReadCapabilityCatalogTests.cs` | AV-01F. Misma lectura permitida, sin aprobar ni rechazar |  |

**Alcance de T26.** B1/B2 integrados. Con Formularios y `formrecords.read`, MCP de Empresa ofrece vista genérica de consulta para contar por estado, buscar y consultar una respuesta (`form_submissions_v2`, `org_form_record_search_v2`, `org_form_record_v2`). `org_pending_v1` lista pendientes administrativos, sin aprobaciones personales. B10 incorpora ayuda visible. Consultar no aprueba ni rechaza. [Matriz](../../spec-parte-canales.md#matriz-por-operación) y [motivos](../../spec-parte-canales.md#lo-que-queda-afuera-y-por-qué).

- **Identidad.** La clave de Empresa no representa al titular. Campana, mis aprobaciones (`formapprovals.decide` y rol destinatario) y envíos propios (`formrecords.create`) esperan conexión personal P5 con membresía vigente. Historial requiere además B5/B10 y período N0. Guardar o quitar espera N2, `notices.save`, conexión de escritura y confirmación. Nunca crear o borrar avisos a mano, marcar leído por chat ni decidir desde Avisos. El leído nace al abrir y la aprobación pertenece a Formularios. N1 no agrega historial personal ni de Plataforma.
- **Plazo.** B9/F4 y tanda B, vista genérica del operador. Primero Asistente, luego P5 personal. `platform.settings.read` para consultar, `platform.settings.manage` para cambiar con versión, motivo, confirmación y segundo factor reciente.
- **AV-01B/F/G.** Al retirar Formularios, denegar también llamadas directas y turnos pendientes, retirar ayuda y conservar la campana y las demás fuentes. Avisar del retiro solo a quien tenía novedades. Al quitar Asistente o Integraciones se pierde solo ese canal. Cotejar permiso, resultado y registro en web, Asistente y Claude.

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../../rules/rabbitmq.md) | Después | N2 · Programar entregas diferidas con outbox. En N1 la novedad queda en la transacción y el aviso en vivo sale después de confirmar. |  |  |  |
| ☆ [Hangfire](../../../../rules/trabajos-de-fondo.md) | Sí | T29 · B8. Ampliar la limpieza existente por lotes y descubrir organizaciones con vencidas. | `NotificationReadCleanupJob.cs` | Se borran solo vencidas incluso con la organización suspendida. |  |
| ☆ [Caché en Redis](../../../../rules/cache.md) | No | Las lecturas comprueban visibilidad vigente. Redis distribuye avisos en vivo sin guardar el historial como caché. |  |  |  |
| ☆ [Cuotas](../../../../rules/cuotas.md) | Sí | T30 · K1. Conservar las cuotas generales de avisos. | `NotificationsController.cs` | Al agotar el cupo se informa el límite sin presentar una lista vacía. |  |
| ☆ [Archivos](../../../../rules/archivos.md) | No | La novedad solo conserva referencias y etiquetas. Para consultar la solicitud se vuelve a validar el acceso en origen. |  |  |  |
| ☆ [Formularios](../../../../rules/integrarse-con-lo-comun.md) | Sí | T31 · B7. Notificar a quien cargó la solicitud al decidir, sin motivo, autor ni respuestas. | `FormApprovalNoticeIssuer.cs` | AV-01D. Se excluyen decisiones propias, clientes y miembros salidos. Una decisión nueva tras volver sí aparece. |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../../../rules/trabajos-de-fondo.md) | Sí | T32 · B8. Conservar la identificación del trabajo notifications.read-cleanup en Plataforma. | `NotificationReadCleanupJob.cs` | La ejecución y sus fallos quedan en el trabajo existente sin listar avisos privados. |  |
| ★ [Registros](../../../../rules/logs.md) | Sí | T33 · B1 y B8. Registrar operación y fallos sin textos, enlaces ni datos personales. | `OperationLog.cs` | Forzar una fuente caída permite diagnosticarla sin exponer la solicitud. |  |
| ★ [Volumen y varias copias](../../../../rules/rendimiento.md) | Sí | T34 · B5 y B8. Usar índices, consulta por página y limpieza coordinada entre copias. | `OrganizationAuditReader.cs` | Con diez y mil filas se mantiene la cantidad de consultas. La limpieza evita trabajo duplicado. |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../../rules/capas-y-flujo.md) | Sí | T35 · B1 y B5. Delegar desde controlador a servicio y desde el puerto al lector de infraestructura. | `NotificationService.cs` | Las pruebas de arquitectura impiden que Application dependa de persistencia concreta. |  |
| ★ [SOLID y responsabilidades](../../../../rules/capas-y-flujo.md) | Sí | T36 · B1. Separar la composición de la lista de la lectura de cada origen. | `NotificationListBuilder.cs` | NotificationServiceTests conserva las fuentes sanas al fallar una. |  |
| ★ [Patrones y piezas que ya existen](../../../../rules/duplicacion.md) | Sí | T37 · B2. Reutilizar la cola de aprobación y sus filtros de correctores. | `IFormApprovalQueueService.cs` | FormApprovalReadTests devuelve exactamente lo que puede decidir cada persona. |  |
| ★ [Inyección de dependencias](../../../../rules/capas-y-flujo.md) | Sí | T38 · B1–B2. Registrar puertos en su capa y capacidades en su módulo. | `DependencyInjection.cs` | El catálogo se resuelve sin pares repetidos de clave y versión de lectura. |  |
| ☆ [Librería antes que código propio](../../../../rules/duplicacion.md) | No | El proveedor actual admite puntos de retorno y el proyecto ya ofrece CursorCodec para paginar. |  |  |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../../rules/tests.md) | Sí | T39 · B1–B2. Cubrir fuentes parciales, denegación, contexto y espacio del catálogo en ambos idiomas. | `AssistantTurnRoomTests.cs` | Los escenarios máximos respetan el tope. Una denegación nunca habilita otra versión. |  |
| ★ [Manual y documentación](../../../../rules/documentacion.md) | Sí | T40 · B1–B2 y F1–F4. Actualizar avisos, aprobaciones, configuración, fichas y ayuda según cada entrega. | `avisos.mdx` | Recorrer «Para probar» con y sin permisos. Manual y pantallas coinciden. |  |
| ★ [Qué se le muestra a Ezequiel](../../../../rules/tests.md) | Sí | T41 · F2 y B10. Mostrar la aprobación de la 82 desde otra sesión y la recuperación de la 51. | `NotificationsPage.test.tsx` | Lucía recibe, guarda y consulta. Tras salir y volver no encuentra la novedad ni su conversación anterior. |  |
