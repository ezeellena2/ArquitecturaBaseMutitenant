---
title: "WhatsApp"
sidebarTitle: "Resumen"
icon: "compass"
description: "Qué hace el módulo y qué necesita para funcionar."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/whatsapp/index) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Conecta con Meta los números de WhatsApp de Plataforma y de cada organización. Con él, una organización atiende chats y manda difusiones, Plataforma responde consultas y cada persona ve lo suyo en «Mensajes». El sistema lo usa además para mandar códigos, invitaciones y avisos.

Es un módulo que se puede sacar: se instala con `AddWhatsAppModule` en cada capa y el núcleo nunca lo referencia ([módulos](/rules/modulos), [quitar WhatsApp](/guides/quitar-whatsapp)). Cómo se usa: [manual de WhatsApp](/manual/whatsapp/index). Cómo se configura Meta, la app y los secretos: [WhatsApp y Meta](/despliegue/whatsapp-y-meta). La decisión de producto es la [ADR 0038](/decisions/0038-whatsapp-de-atencion).

## El recorrido de una conversación

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Un cliente empieza una conversación"] --> B["Meta avisa, y el mensaje se guarda y entra en la cola"]
  B --> C["Contesta el bot o el Asistente, según lo que eligió la organización"]
  C -->|"Si hace falta una persona"| D["Pasa a un equipo, y alguien la toma"]
  C --> E["La respuesta sale por Meta"]
  D --> E
  E --> F["El chat muestra si llegó y si se leyó"]
```

**Por ejemplo:** un cliente que no escribía hace más de un día manda un mensaje fuera de hora. El bot le contesta «Fuera de horario» y, si la organización lo armó, un menú. Si elige una opción que va a un equipo, el chat queda «Sin tomar» hasta que alguien lo toma y le responde.

## Dónde está cada parte

Esta página reúne lo común: las rutas con sus permisos y los puertos del núcleo.

| Parte | Página | Qué cubre |
|---|---|---|
| Números | [Números](/features/whatsapp-numeros) | Números y su salud, Número de Plataforma, Países habilitados, Cuota de códigos |
| Atención | [Atención](/features/whatsapp-atencion) | Bot, Equipos y atención, Modo de atención y asistentes, Archivos del chat |
| Contactos | [Contactos](/features/whatsapp-contactos) | Contactos, Cargar teléfonos |
| Plantillas y difusiones | [Plantillas y difusiones](/features/whatsapp-plantillas-y-difusiones) | Plantillas, Difusiones |
| Formularios y Flows | [Formularios y Flows](/features/whatsapp-flows) | Formularios por WhatsApp, Lo que exige Meta en un Flow |
| Entrada y entrega | [Entrada y entrega](/features/whatsapp-entrega) | Webhook y entrada durable, Operación y entrega, Trabajos de fondo |
| Privacidad | [Privacidad](/features/whatsapp-privacidad) | Vínculos y privacidad |

**En pantalla.** En Contactos, Equipos, Plantillas, Números, Difusiones, Asistentes y Preguntas sin respuesta, el nombre abre una consulta breve y el ⋮ tiene las acciones permitidas. En las bandejas, elegir una conversación abre el hilo, y volver conserva la búsqueda y los filtros. Las acciones del equipo dependen de quién tiene el chat y del acceso vigente.

## Rutas y permisos

Todas las rutas de organización llevan `[Access(Business)]` y `[FeatureGate("whatsapp")]`; las de Plataforma, `[Access(Platform)]` y la ruta instalada del módulo; las personales, `[Access(Consumer)]` y la feature. El contrato completo está en el [OpenAPI](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/contracts/openapi.json).

| Ruta (después de /api/) | Permiso | Además |
|---|---|---|
| `organization/whatsapp/customers/conversations*`, `contacts*` | `whatsapp.customers` | |
| `organization/whatsapp/internal/conversations*` | `whatsapp.internal` | |
| `organization/whatsapp/broadcasts*` | `whatsapp.broadcasts` | |
| `organization/whatsapp/numbers*` (y `…/{id}/bot`), `teams*`, `templates*` | `whatsapp.manage` | `teams/{id}/assistant` pide la feature `assistant` |
| `organization/whatsapp/assistant/agents*`, `attention`, `unanswered-topics*` | `whatsapp.manage` | features `whatsapp` y `assistant` |
| `organization/whatsapp/{bandeja}/conversations/{id}/assistant-mode` | `whatsapp.manage` y el de la bandeja | feature `assistant` |
| `organization/whatsapp/untaken` | ninguno propio | cuenta solo las bandejas que la persona puede ver |
| `organization/whatsapp/phone-imports*` («Cargar teléfonos») | `users.invite` | |
| `organization/whatsapp/settings` | `settings.read` (GET), `settings.manage` (PUT) | |
| `platform/whatsapp/number*`, `bot`, `teams*`, `templates*` | `platform.whatsapp.manage` | |
| `platform/whatsapp/conversations*`, `untaken` | `platform.whatsapp.attend` | |
| `platform/whatsapp/settings` | `platform.settings.manage` | |
| `me/whatsapp/conversations*` («Mensajes»), `chats*` (vincular desde Mi cuenta) | acceso personal | |
| `GET/POST /webhooks/whatsapp` | anónima | sin feature de organización; 404 común sin los dos secretos del webhook |

- Solo el Dueño recibe de entrada los cuatro permisos de organización; son de organización, no de empresa. Los dos de Plataforma se suman a quien tiene `platform.operators.manage` ([Permisos](/rules/permisos)).
- Las bandejas, «Mensajes» y «Sin tomar» se actualizan con los avisos en vivo del tema `whatsapp` ([ADR 0078](/decisions/0078-avisos-en-vivo-por-sse)), sin sondeo.
- Los errores salen como ProblemDetails con `code` y `traceId`; los textos es/en los aporta el módulo por `IErrorTextSource` (`WhatsAppTexts.resx`).
- Cada pantalla con permiso tiene su artículo de ayuda es/en en `Infrastructure/Modules/Assistant/Help/Articles/whatsapp/`, con el permiso y el módulo de su pantalla.

## Plantillas

Ver [Plantillas y difusiones](/features/whatsapp-plantillas-y-difusiones#plantillas).

## Lo que exige Meta en un Flow

Ver [Formularios y Flows](/features/whatsapp-flows#lo-que-exige-meta-en-un-flow).

## Operación y entrega

Ver [Entrada y entrega](/features/whatsapp-entrega#operación-y-entrega).

## Vínculos y privacidad

Ver [Privacidad](/features/whatsapp-privacidad#vínculos-y-privacidad).

## Puertos del núcleo

| Puerto | Para qué lo usa WhatsApp |
|---|---|
| `ILoginCodeChannel`, `ILoginCodeAdmission` | mandar códigos de ingreso y publicar sus países |
| `IInvitationChannel`, `IInvitationAdmission`, `IAccountNoticeChannel`, `IChannelSender`, `IChannelReceiptSender` | invitaciones y avisos de la cuenta por el número de Plataforma, con la constancia de si Meta los aceptó |
| `IOutboxDeliveryObserver`, `IOutboxAcceptanceContinuation`, `IOutboxRetentionParticipant` | anotar entrega y pasar el estado final antes de borrar |
| `IPhoneLinkObserver`, `IActiveMemberPhoneReader` | vincular por teléfono verificado y reconocer a los empleados |
| `IMemberAccessObserver`, `IPlatformOperatorAccessObserver`, `IAccountSuspensionObserver`, `IAccountDeletionParticipant` | soltar chats y borrar datos ante cambios de la cuenta |
| `INoticeRecipientObserver`, `IModuleActivationObserver` | retomar un aviso que esperaba, cuando alguien ya lo puede recibir o cambia el módulo |
| `IEmailDispatchPolicy` | volver a mirar un correo «Chats esperando» justo antes de que salga |
| `IOutboxValidityObserver` | volver a dejar el cierre de cada difusión, cuando Plataforma acorta la vigencia |
| `IConsumerInteractionSource`, `INotificationSource`, `IPendingGroupSource`, `IModuleHomeCardSource`, `ILiveNoticeTopicGuard` | «Mensajes», avisos, «Para resolver», la tarjeta del inicio y avisos en vivo |
| `IStructured*` | Formularios ([Formularios y Flows](/features/whatsapp-flows#formularios-por-whatsapp)) |
| `ISpeechTranscriber`, `IAssistantActionPreparationSource`, `IConversationTopicActionReader`, `IReportDatasetSource` | el Asistente en los chats, sus acciones y sus reportes |
| `IFeatureDefinitionContributor`, `IFeatureAvailabilityPolicy`, `IModuleLimitContributor`, `IModuleDataSeedContributor`, `IDurableIdempotencyContributor`, `IPersistenceModelContributor`, `IQueuedMessageContributor`, `IBackgroundSafetyNetParticipant`, `IFileUseContributor`, `IStoredFileReadPolicy`, `IContentSecurityPolicySource`, `IErrorTextSource`, `IAuditTextSource` | enchufar la feature con sus topes y sus datos iniciales, los reintentos sin duplicar, el modelo EF, las colas, la red de seguridad, los archivos, la CSP y los textos |

Sin el módulo, cada puerto tiene su versión vacía o apagada y el ingreso ofrece solo correo y Google.

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/WhatsApp` | entidades, estados, límites y errores del módulo |
| `src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp` | servicios, puertos propios, modelos, validación y textos |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp` | clientes de Meta, webhook, entrada, trabajos de fondo y persistencia |
| `src/ArquitecturaBaseMultitenant.Api/Modules/WhatsApp` | controllers, contratos, filtros y cuotas |
| `ArquitecturaBaseMutitenantFront/src/modules/whatsapp` | pantallas de WhatsApp |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/WhatsApp` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/WhatsApp` | casos de uso |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/WhatsApp` | HTTP, entrada real y aislamiento |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/WhatsApp` | guardas del módulo |

## Lo verifica

- `WhatsAppOrganizationInboundTests` comprueba que, al reactivar, las [entradas aplazadas](/features/whatsapp-entrega#webhook-y-entrada-durable) se retoman en sus vencimientos y el drenaje termina. `WhatsAppBroadcastPacingTests` cubre el ritmo de salida de las [difusiones](/features/whatsapp-plantillas-y-difusiones#difusiones). [DispatchCutoverTests](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/WhatsApp/DispatchInteractiveTrafficTests.cs) comprueba que el tráfico interactivo avanza durante una difusión.

- **Contrato y accesos:** `AccessDeclarationTests`, `ModuleControllersTests` y `LoginMethodsCapabilitiesTests` frenan una ruta sin acceso declarado, un controller del módulo fuera de lugar o un canal publicado sin estar disponible.
- **Webhook y entrada:** `WhatsAppWebhookTests` (firma, tamaño, commit, deduplicación y propietario original), `WhatsAppWebhookReaderTests` (campos que se leen y se ignoran) y `WhatsAppInboundProcessorTests` (cola, leases, orden y backoff en PostgreSQL real). `WhatsAppInboundPauseTests` comprueba que lo que recibe una organización en pausa espera sin gastar intentos, entra una vez y en orden y no demora a las demás, y `WhatsAppInboundRetryWriterTests`, a qué hora se vuelve a probar.
- **Texto y bot:** `WhatsAppSafeTextPolicyTests` frena un código guardado en claro; `WhatsAppBotTests`, una respuesta con token o una apropiación de historia ajena.
- **Números:** `WhatsAppChannelTests` y `WhatsAppNumbersTests` cubren estados, reconexión y dueña única de la cuenta.
- **Configuración y países:** `WhatsAppSettingsServiceTests` cubre plazos, países sin tarifa y el 409 de versión.
- **Difusiones e invitaciones:** `WhatsAppBroadcastTests`, `WhatsAppOptOutPolicyTests` y `WhatsAppPhoneImportQuotaGuardTests`.
- **Salida:** `WhatsAppCloudClientTests` y `WhatsAppOutboxTests` frenan un reply vencido o un reintento de lo que quedó sin confirmar.
- **Privacidad:** `WhatsAppPhoneLinkObserverTests`, `WhatsAppAccountLifecycleTests`, `WhatsAppRetentionTests`, `WhatsAppChatContentIsolationTests` (purga sin cruce entre organizaciones) y `WhatsAppChatContentTests` (contenido nunca consultado en SQL).
- **Avisos:** `WhatsAppWaitingEmailRendererTests` y `WhatsAppWaitingNoticeTests`.
- **Cuota de códigos:** `WhatsAppCodeQuotaTests`, `WhatsAppQuotaEnqueueTests` y `WhatsAppCodeQuotaPersistenceTests`.
- **Formularios y asistente:** `WhatsAppFlowBuilderTests`, `WhatsAppFlowPrefillTests`, `WhatsAppAuthoringButtonPolicyTests`, `FormDocumentRecordTests` y `ConversationActionCatalogTests`.
- **Ayuda:** `WhatsAppHelpArticleTests` frena una pantalla nueva sin su artículo.

---

*Revisado el 27/12/2026.*
