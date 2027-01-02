---
title: "Asistente"
sidebarTitle: "Resumen"
icon: "compass"
description: "Qué puede hacer la IA y qué queda siempre en manos de una persona."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/asistente/index) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Un chat con IA que lee con los permisos de quien pregunta, arma reportes y prepara formularios y catálogos. No guarda nada por su cuenta: lo confirma la persona. Está en el Inicio de cada acceso (persona, organización y Plataforma), desde el ícono contextual de cualquier pantalla privada (Base común de IA, E1a) y también contesta los chats de WhatsApp en modo Asistente. Los demás cambios, como invitar o cambiar un rol, son solo de una organización y [hoy no se ofrecen](/features/asistente-acciones). Es el módulo quitable `assistant`. Cómo se usa: [manual del Asistente](/manual/asistente/index).

## El recorrido de una pregunta

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La persona pregunta"] --> B["Se comprueban su permiso y su cupo"]
  B --> C["La IA pide los datos que necesita"]
  C --> D["El sistema los lee con los permisos de esa persona"]
  D --> E["Responde en el chat"]
  D --> F["Arma un reporte para descargar"]
  D --> G["Prepara un formulario o un catálogo"]
  G --> H["La persona lo confirma y se guarda"]
```

**Por ejemplo:** alguien escribe «Mostrame las invitaciones pendientes». La IA pide la lectura `org_invitations` y el sistema la corre con los permisos de esa persona. Si no tiene `users.read`, esa lectura ni siquiera se le ofrece a la IA. Si ya usó su cupo del día, no se llama a la IA y ve el motivo.

## Dónde está cada parte

| Parte | Página | Qué cubre |
|---|---|---|
| Configuración y topes | [Configuración y topes](/features/asistente-configuracion) | estado, claves, modelos, cupo diario, topes del mes, avisos y uso |
| Turnos | [Turnos](/features/asistente-turnos) | admisión, cola, consultas a la vez, versiones del motor, SSE y proveedor |
| Conversaciones | [Conversaciones](/features/asistente-conversaciones) | adjuntos, exportación, retención, bajas y privacidad del contexto |
| Lecturas y acciones | [Lecturas y acciones](/features/asistente-acciones) | lecturas y reportes, propuestas de acciones, autoría y audio en el Inicio |
| WhatsApp | [WhatsApp](/features/asistente-whatsapp) | canal, casos, cómo responde y asistentes por equipo |

Decisiones: [0048](/decisions/0048-asistente), [0049](/decisions/0049-precisiones-whatsapp-y-asistente), [0064](/decisions/0064-reglas-de-toda-la-ia) (reglas de toda la IA), [0068](/decisions/0068-acciones-del-asistente) y [0074](/decisions/0074-ia-integral-reportes-y-mcp).

## Accesos y permisos

| Acceso | Chat | Gestión | Se prende con |
|---|---|---|---|
| Persona (`/api/me/assistant`) | implícito, sin roles | — | `personalEnabled` de Plataforma (apagado de entrada) |
| Empresa (`/api/organization/assistant`) | `assistant.use` | `assistant.configure` (configuración y uso) | el módulo `assistant` de la organización (`[FeatureGate]`) |
| Plataforma (`/api/platform/assistant`) | `platform.assistant.use` | `platform.assistant.configure` (configuración y modelos), `platform.assistant.read` (uso) | la instalación del módulo |

- `assistant.use` está en todos los roles de sistema, también Administrador de empresa (`SystemRoles.CreateCompanyAdmin`); `assistant.configure`, solo en Dueño. Una asignación de empresa activa proyecta `assistant.use` a la organización (`Permissions.OrganizationProjectedFromCompany`), sin elevar nada más.
- La política por organización (`AssistantOrganizationPolicy`, solo `AllowOwnKey`) se lee con `platform.tenants.read` y se cambia con `platform.tenants.manage`, con motivo y `SecurityEvent`.
- Apagado o retirado, el módulo responde 404 `Http.NotFound`, sin nombrarse. Un recurso de otra persona u organización también es 404, aunque quien pide sea Dueño u operador con todos los permisos.
- Conversaciones, mensajes, adjuntos, turnos, propuestas, reportes, configuración de la organización y uso viven en `tenant`, con RLS forzado; el historial de los operadores, el catálogo de modelos, la configuración global y la aceptación del aviso, en `platform`. Los declara el contribuidor del módulo, así que sin él no existen esas tablas.

Desde el ícono, **Cerrar** o **Esc** permite volver a la pantalla sin aceptar el aviso de primera consulta. El aviso se vuelve a mostrar al abrir el Asistente hasta que la persona lo acepte.

## Qué podés pedirme

Si el modelo busca una operación concreta en `assistant_catalog` y no está disponible, recibe el motivo cuando la búsqueda identifica uno solo. Por ejemplo, puede indicar que falta **Ver la auditoría**. Los motivos se arman con las declaraciones del mismo acceso. No incluyen nombres de herramientas restringidas, registros ni totales. El catálogo HTTP de la persona sigue mostrando solo lo que puede usar.

Desde Inicio o el panel, buscá por tema o ejemplo. En **Lo que puedo usar**, elegir una pregunta la agrega al borrador del panel sin enviarla. El catálogo agrupa por área las guías, consultas, reportes y acciones habilitadas. El acceso, los permisos, los módulos y la calificación de cada acción determinan qué aparece. **Toda la organización** y **Asistente → Catálogo** en Plataforma permiten inspeccionar permisos y motivos de indisponibilidad. Los ejemplos de esas vistas son informativos.

## Rutas

En los tres accesos, `GET …/assistant/capabilities` muestra las guías, consultas, reportes y acciones disponibles. Con `all=true` incluye lo apagado dentro del acceso actual y exige `assistant.configure` en Empresa o `platform.assistant.read` en Plataforma. Personal no admite esa ampliación. `GET /api/platform/assistant/catalog` muestra el inventario de los tres accesos a quien tiene `platform.assistant.read`, sin entrar en organizaciones ni consultar a un proveedor.

La lectura `assistant_catalog@1` busca por área, ejemplo o descripción dentro de la vista personal del acceso vigente. La fuente conserva los requisitos de permisos y módulos hasta que se entrega la respuesta. Una credencial MCP descubre su propio catálogo con `tools/list`.

El OpenAPI generado es la fuente de cuerpos, ejemplos y errores por campo. Toda entrada HTTP está en `Api/Modules/Assistant/Contracts`.

Las rutas del chat se repiten igual en los tres lados: `/api/organization/assistant`, `/api/me/assistant` y `/api/platform/assistant`; la tabla las muestra con el de Organización.

| Método y ruta | Permiso además del uso del lado | Qué hace |
|---|---|---|
| `GET /api/organization/assistant` | — | El estado (`AssistantStateResponse`): configurado, modelos, consultas rápidas, cupo del día y su corte, tope del mes, aviso, retención, topes de adjuntos, `context` (si la copia admite contexto de pantalla) y, en Empresa, `audioRecording`. |
| `POST /api/organization/assistant/notice` | — | Acepta el aviso de IA de esa versión («Entendido»), después de los documentos legales vigentes. |
| `GET`, `POST /api/organization/assistant/conversations` | — | Lista con cursor (20 por defecto, 100 como mucho, filtro `saved`) y crea una conversación vacía, sin llamar a la IA. |
| `GET`, `PUT`, `DELETE /api/organization/assistant/conversations/{id}` | — | Lee con los mensajes en orden (50 por página, con `context`, `sources` filtradas por permisos vigentes y `choices`), renombra o guarda con `version`, y borra con sus archivos. |
| `POST …/conversations/{id}/messages` | — | Admite un turno (opcionalmente con `context` de la pantalla actual) y responde el stream SSE (los eventos `tool` incluyen `label` traducido); la repetición de un turno terminado devuelve su `TurnResult` en JSON. |
| `POST …/conversations/{id}/turns/{turnId}/stop` | — | Detiene el turno; el resultado queda `Stopped`. |
| `POST /api/organization/assistant/quick/{key}` | los de la lectura | Consulta rápida: corre una lectura fija sin proveedor, sin cuota ni costo, y crea la conversación si falta. |
| `PUT …/messages/{messageId}/feedback` | — | «Me sirvió» o «No me sirvió» sobre una respuesta propia. |
| `POST`, `GET`, `DELETE …/conversations/{id}/attachments[/{attachmentId}]` | — | Sube un archivo (multipart, uno por pedido), lo descarga privado (`no-store`, `nosniff`) o borra uno pendiente. |
| `GET …/conversations/{id}/export?format=markdown\|pdf` | — | Descarga la conversación propia. |
| `POST /api/organization/assistant/audio`, `GET …/audio/{requestId}[/file]` | — | Sube un audio para transcribir (202), consulta su estado (`Pending`, `Ready`, `Failed`) y lo descarga. Solo Empresa. |
| `GET …/proposals/{id}`, `POST …/proposals/{id}/attempts`, `POST …/proposals/{id}/applied` | — | Propuestas de acciones: [Lecturas y acciones](/features/asistente-acciones#acciones-crear-editar-y-eliminar). Solo Empresa. |
| `GET …/reports/{id}`, `POST …/reports/{id}/export` | el del dataset | Reportes: [Reportes](/features/reportes). Solo Empresa. |
| `GET`, `PUT /api/organization/assistant/settings` | `assistant.configure` | Configuración de la organización. |
| `GET /api/organization/assistant/usage` | `assistant.configure` | Uso del mes por día o por persona. |
| `GET`, `PUT /api/platform/assistant/settings` | `platform.assistant.configure` | Configuración global. |
| `GET /api/platform/assistant/usage` | `platform.assistant.read` | Uso del mes por organización, más Personas y Operadores. |
| `GET`, `POST /api/platform/assistant/models`, `PUT /api/platform/assistant/models/{id}` | `platform.assistant.configure` | Catálogo de modelos y precios. |
| `GET`, `PUT /api/platform/tenants/{tenantId}/assistant/policy` | `platform.tenants.read` / `.manage` | `allowOwnKey` de una organización. |

- El módulo se prende y apaga con el contrato de Módulos (`/api/platform/tenants/{id}/features/{featureKey}` con la clave `assistant`): ver [Módulos habilitados](/rules/modulos-habilitados).
- No hay ruta para borrar un modelo (se da de baja), ni URL pública de un adjunto, ni herramientas que guarden datos del negocio: el asistente lee, propone y arma reportes.
- Los `POST` que crean llevan `Idempotency-Key` ([No duplicar](/rules/idempotencia)); las escrituras con `version` responden 409 `General.ConcurrencyConflict` si otro cambió antes.

## Lecturas y reportes

En la aplicación, la selección parte de las herramientas autorizadas al tomar el turno. Prioriza el tema de la pregunta, la ficha actual y las descripciones y ejemplos de cada fuente en español e inglés. Para una continuación sin tema identificado puede usar la pregunta previa. La oferta inicial admite hasta seis lecturas temáticas, además del catálogo y las herramientas comunes pertinentes. Las palabras adicionales de una fuente van en `Read.<clave>@<versión>.Keywords`. No cambian el esquema público. Un verbo de cambio en la pregunta, también con el pronombre pegado («sacale el rol»), suma de entrada las herramientas de las acciones. Sin él, se encuentran por el catálogo. La selección es local y no consume una llamada al proveedor.

Una búsqueda por tema en `assistant_catalog` puede incorporar al paso siguiente declaraciones incluidas en el catálogo vigente y autorizadas desde el inicio. Una llamada de la misma tanda no puede usar una herramienta recién descubierta. El motor conserva los controles de espacio, ejecución, lectura y entrega. La pantalla no concede acceso a los datos de un informe ni a una ficha. Al perder el módulo, se quitan la referencia y sus sugerencias. Cuando solo falta `record.requiredPermission`, se conserva la pantalla sin enviar el identificador de la ficha.

`AssistantToolSelectionTests` cubre qué preguntas traen las acciones. El tamaño de la oferta se controla con el pedido serializado en `AssistantTurnRoomTests`. La cota de 32.700 es una reserva técnica de contexto, no una medición de tokens facturados.

Ver [Lecturas y acciones](/features/asistente-acciones#lecturas-y-reportes).

## Acciones: crear, editar y eliminar

Ver [Lecturas y acciones](/features/asistente-acciones#acciones-crear-editar-y-eliminar).

## Privacidad del contexto histórico

Ver [Conversaciones](/features/asistente-conversaciones#privacidad-del-contexto-histórico).

## Cómo responde

Ver [WhatsApp](/features/asistente-whatsapp#cómo-responde).

## Errores

Antes del stream son ProblemDetails con `code` y `traceId`; después, el evento `error`. Los textos en es y en están en `AssistantTexts.resx`; los 429 y 503 publican `Retry-After`.

| HTTP | Código | Texto |
|---|---|---|
| 404 | `Assistant.Conversation.NotFound`, `Attachment.NotFound`, `Turn.NotFound`, `Model.NotFound`, `Proposal.NotFound`, `Report.NotFound`, `Audio.NotFound` | «No encontramos esa conversación.» y sus pares |
| 409 | `Assistant.Conversation.Unavailable` | «Esta conversación no está disponible. Podés borrarla.» |
| 400 | `Assistant.Settings.NotConfigured` | «El asistente todavía no está configurado.» |
| 400 | `Assistant.Settings.KeyRejected` | «La clave no es válida.» |
| 403 | `Assistant.Settings.OwnKeyNotAllowed` | «La plataforma no habilitó tu propia clave.» |
| 400 | `Assistant.Settings.AlertRecipientRequired` | «Para usar la clave de tu organización, algún Dueño tiene que tener un correo verificado.» |
| 400 | `Assistant.Settings.PlatformLimitsReadOnly` | «Estos topes los fija la plataforma.» |
| 400 / 409 | `Assistant.Model.NotAllowed` / `Model.AlreadyExists` | «Elegí un modelo habilitado.» / «Ese modelo ya está en el catálogo.» |
| 400 | `Assistant.Notice.AcceptanceRequired` | «Leé el aviso antes de tu primera consulta.» |
| 429 | `Assistant.Limit.DailyReached`, `MonthlyReached`, `PersonalMonthlyReached` | «Usaste tus consultas de hoy.», «La organización llegó al tope del mes del asistente.», «El asistente llegó al cupo de uso de este mes.» |
| 409 | `Assistant.Turn.InProgress` | «Esperá o detené la respuesta actual.» |
| 403, al cerrar la respuesta | `Assistant.Turn.AccessRevoked` | «Ya no tenés permiso para ver eso.» |
| 400 / 413 | `Assistant.Attachment.UnsupportedType`, `TooLarge`, `TooMany`, `TooManyPending` | «Adjuntá una imagen o un PDF.», «El archivo pesa más de 10 MB.», … |
| 409 | `Assistant.Attachment.AlreadyUsed` | «Ese adjunto ya es de un mensaje.» |
| 429 / 400 | `Assistant.Attachment.UploadBusy`, `UploadQueueFull` / `UploadTimedOut` | «Ya estás subiendo un archivo. Esperá a que termine.», … |
| 400 | `Assistant.QuickQuery.NotAvailable` | «Esa consulta no está disponible.» |
| 503 y otros | `Assistant.Provider.Unavailable`, `CredentialRejected`, `Limited`, `ModelRejected`, `Rejected`, `Uncertain`, `KeyUnreadable`, `Assistant.Provider.UnsupportedProvider`, `PlatformUnavailable` | «El asistente no responde ahora.» y uno por falla |
| 400 | `Assistant.Provider.ContextTooLarge` | «La conversación o los adjuntos son demasiado grandes. Empezá una nueva.» |
| 500 | `Assistant.Export.Failed` | «No pudimos exportar la conversación.» |
| 409 | `Assistant.Proposal.Unavailable`, `AlreadyApplied`, `NotApplied` | «Esta propuesta ya no está disponible.», «Esta propuesta ya se guardó.», «No pudimos confirmar que se guardó.» |
| como dato | `Assistant.Action.NotAvailable`, `Invalid`, `OnePerTurn` | vuelven al modelo, no a la pantalla |
| 409 / 400 | `Assistant.Report.Unavailable`, `TooManyRows`, `OnePerTurn` | ver [Reportes](/features/reportes#errores) |

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Assistant` | entidades, estados, límites del canal y errores |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant` | servicios, herramientas, acciones, lecturas propias, validación y textos |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Actions` | registro de acciones y lista de calificadas |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant` | proveedor, transcripción, worker de turnos, persistencia, correos, exportación y retención |
| `src/ArquitecturaBaseMultitenant.Api/Modules/Assistant` | controllers, contratos y transporte SSE |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Assistant` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Assistant` | casos de uso |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant` | HTTP, aislamiento y turnos durables |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Assistant` | guardas del módulo |

## Lo verifica

- `AssistantCapabilitiesEndpointTests` comprueba los accesos al catálogo, los permisos para ampliar la vista y el aislamiento entre accesos. `AssistantDynamicAuthorizationTests` prueba que el cambio de permisos se refleje en la consulta del catálogo sin llamar a un proveedor. `HelpArticleCatalogTests` controla los pasos y las búsquedas en ambos idiomas.

- `AssistantConversationAgentTests` y `AssistantChannelProposalTests` cubren la [recuperación de la propuesta del canal](/features/asistente-whatsapp#cómo-responde) y el aislamiento del recibo. `AssistantModelCatalogTests` verifica la selección de modelos y `AssistantProviderAdapterTests` comprueba que la clave de una organización no se puede abrir en otra.

- Domain: `AssistantStateTests`, `AssistantConversationActivityTests`, `AssistantSnapshotRetentionTests`, `AssistantSystemRoleTests` y `AssistantTurnOfferedActionsTests`: estados, actividad, plazo de repetición, permisos de los roles de sistema y el sello de acciones.
- Application: `ReadCapabilityCatalogTests` (una herramienta por lectura), `AssistantActionCatalogTests` (el registro y las tres herramientas), `AssistantCostTests`, `AssistantSnapshotPrivacyTests`, `AssistantSettingsTests` y `AssistantBudgetEmailRendererTests` (los seis correos del tope).
- API (Docker), aislamiento y permisos: `AssistantConversationIsolationTests` y `AssistantDurableAuthorizationTests` frenan leer o seguir lo ajeno; `AssistantAuthorizationTests` y `AssistantUsageAuthorizationTests`, los permisos; `AssistantHistoryLinkTests`, los enlaces vencidos; `AssistantDeletedSubjectSavedConversationTests`, las cuentas borradas.
- API, cupos y turnos: `AssistantStateFinanceReaderTests`, `AssistantStateBudgetTests`, `AssistantUsageFinanceTests` y `AssistantPersonalMonthlyBudgetTests` (cupos y topes); `AssistantBudgetOutboxTests` (avisos); `AssistantTurnPlacesTests` y `AssistantStreamQueueTests` (consultas a la vez y el evento `queue`); `AssistantActionTurnTests` (el sello y lo que va al proveedor).
- API, proveedor y archivos: `AssistantAnthropicTransportTests`, `AssistantProviderAdapterTests` y `AssistantProviderFailureTests`; `AssistantUploadSlotTests`, `AssistantRetentionTests` y `AssistantExportTests`; `AssistantChannelProposalTests` (acciones del canal); `AssistantAudioTests`, `AssistantAuthoringModelPolicyTests` y `FormDocumentEvaluationTests` (audio y autoría con proveedores simulados).
- Arquitectura: `AssistantApprovedContractTests`, `AssistantQualityContractTests`, `InstalledAssistantPersistenceModelTests`, `CapabilityArchitectureTests` (las fuentes del catálogo), `AssistantActionDeclarationTests` y `AssistantActionContractTests` (cada acción declarada, con una teoría por acción).

---

*Revisado el 28/12/2026.*
